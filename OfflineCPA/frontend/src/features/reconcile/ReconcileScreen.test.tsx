import { fireEvent, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';

import { ReconcileScreen } from './ReconcileScreen';

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

afterEach(() => {
  vi.unstubAllGlobals();
});

interface Call {
  url: string;
  method: string;
  body?: string;
}

function install(handler: (call: Call) => Response | Promise<Response>) {
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    return handler({ url, method: init?.method ?? 'GET', body: init?.body as string | undefined });
  }));
}

const accounts = [
  { accountId: 'a1', code: '1010', name: 'Checking', type: 'asset', isActive: true },
];

const lines = [
  { entryId: 'e1', date: '2026-06-05', memo: 'Deposit', amount: 100 },
  { entryId: 'e2', date: '2026-06-10', memo: 'Supplies', amount: -25 },
];

const finishedResult = {
  id: 'r1',
  accountId: 'a1',
  accountCode: '1010',
  accountName: 'Checking',
  periodId: 'p1',
  periodName: 'Fake Period 2026',
  statementEndDate: '2026-06-30',
  statementEndingBalance: 75,
  clearedSum: 75,
  difference: 0,
  clearedEntryIds: ['e1', 'e2'],
  finishedAtUtc: '2026-11-25T12:00:00Z',
};

const undoResult = {
  id: 'u1',
  accountId: 'a1',
  accountCode: '1010',
  accountName: 'Checking',
  periodId: 'p1',
  periodName: 'Fake Period 2026',
  statementEndDate: '2026-06-30',
  undoneAtUtc: '2026-11-25T13:00:00Z',
};

const statusResult = (reconciled: boolean) => ({
  accountId: 'a1',
  statementEndDate: '2026-06-30',
  reconciled,
});

/** Accounts answer, the worksheet answers, and every call is captured. */
function installBooks(calls: Call[] = []) {
  install((call) => {
    calls.push(call);
    if (call.url === '/api/ledger/accounts') return json(accounts);
    if (call.url.startsWith('/api/reconcile/accounts/a1/lines')) return json({ lines });
    if (call.url.startsWith('/api/reconcile/accounts/a1/status')) return json(statusResult(false));
    if (call.url === '/api/reconcile/accounts/a1/finish') return json(finishedResult);
    return json({ error: 'unexpected' }, 500);
  });
}

async function fillStatement(endingBalance: string) {
  fireEvent.change(await screen.findByLabelText('Statement end date'), { target: { value: '2026-06-30' } });
  fireEvent.change(screen.getByLabelText('Statement ending balance'), { target: { value: endingBalance } });
  await screen.findByText('Deposit');
}

describe('ReconcileScreen', () => {
  it('shows a loading state until the accounts answer', () => {
    install(() => new Promise(() => undefined));
    render(<ReconcileScreen />);
    expect(screen.getByText('Loading the books.')).toBeTruthy();
  });

  it('shows an error from the API', async () => {
    install((call) => {
      if (call.url === '/api/ledger/accounts') return json({ error: 'Could not read the books.' }, 400);
      return json({ error: 'nope' }, 400);
    });
    render(<ReconcileScreen />);
    const alert = await screen.findByRole('alert');
    expect(alert.textContent).toContain('Could not read the books.');
    expect(alert.textContent).toContain('Error.');
  });

  it('lists the posted lines and tracks the difference live as lines are ticked', async () => {
    installBooks();
    render(<ReconcileScreen />);
    await fillStatement('75.00');

    const finish = screen.getByRole('button', { name: 'Finish reconciliation' }) as HTMLButtonElement;
    expect(finish.disabled).toBe(true);
    expect(screen.getByText(/Difference \$75\.00/)).toBeTruthy();

    fireEvent.click(screen.getByLabelText('Cleared 2026-06-05 Deposit'));
    expect(screen.getByText(/Difference \u2212\$25\.00/)).toBeTruthy();
    expect(finish.disabled).toBe(true);

    fireEvent.click(screen.getByLabelText('Cleared 2026-06-10 Supplies'));
    expect(screen.getByText(/Difference \$0\.00/)).toBeTruthy();
    expect(finish.disabled).toBe(false);

    // Unticking moves the difference back off zero and Finish goes off again.
    fireEvent.click(screen.getByLabelText('Cleared 2026-06-10 Supplies'));
    expect(screen.getByText(/Difference \u2212\$25\.00/)).toBeTruthy();
    expect(finish.disabled).toBe(true);
  });

  it('finishes when the difference is $0.00 and shows the returned record', async () => {
    const calls: Call[] = [];
    installBooks(calls);
    render(<ReconcileScreen />);
    await fillStatement('75.00');
    fireEvent.click(screen.getByLabelText('Cleared 2026-06-05 Deposit'));
    fireEvent.click(screen.getByLabelText('Cleared 2026-06-10 Supplies'));

    fireEvent.click(screen.getByRole('button', { name: 'Finish reconciliation' }));

    const status = await screen.findByRole('status');
    expect(status.textContent).toContain('Reconciled Checking through Jun 30 2026');
    const finish = calls.find((call) => call.url === '/api/reconcile/accounts/a1/finish');
    expect(finish?.method).toBe('POST');
    expect(JSON.parse(finish?.body ?? '')).toEqual({
      statementEndDate: '2026-06-30',
      statementEndingBalance: 75,
      clearedEntryIds: ['e1', 'e2'],
    });
  });

  it('keeps Finish off while the ending balance is not a valid amount', async () => {
    installBooks();
    render(<ReconcileScreen />);
    await fillStatement('75.00');
    fireEvent.change(screen.getByLabelText('Statement ending balance'), { target: { value: 'abc' } });

    const finish = screen.getByRole('button', { name: 'Finish reconciliation' }) as HTMLButtonElement;
    expect(finish.disabled).toBe(true);
    expect(screen.getByText(/Difference —/)).toBeTruthy();
    expect(screen.getByText(/Finish stays off until the difference is \$0\.00/)).toBeTruthy();
  });

  it('shows the server refusal when the finish call is refused', async () => {
    install((call) => {
      if (call.url === '/api/ledger/accounts') return json(accounts);
      if (call.url.startsWith('/api/reconcile/accounts/a1/lines')) return json({ lines });
      if (call.url === '/api/reconcile/accounts/a1/finish') return json({ error: 'The difference is 25.00.' }, 400);
      return json({ error: 'unexpected' }, 500);
    });
    render(<ReconcileScreen />);
    await fillStatement('75.00');
    fireEvent.click(screen.getByLabelText('Cleared 2026-06-05 Deposit'));
    fireEvent.click(screen.getByLabelText('Cleared 2026-06-10 Supplies'));

    fireEvent.click(screen.getByRole('button', { name: 'Finish reconciliation' }));

    const alert = await screen.findByRole('alert');
    expect(alert.textContent).toContain('The difference is 25.00.');
  });

  it('keeps the undo button hidden while the statement period is not reconciled (BG-237)', async () => {
    installBooks();
    render(<ReconcileScreen />);
    await fillStatement('75.00');

    expect(screen.queryByRole('button', { name: 'Undo reconciliation' })).toBeNull();
  });

  it('undoes a reconciliation, hides the button, and shows it again after a re-finish (BG-237)', async () => {
    const calls: Call[] = [];
    let reconciled = true;
    install((call) => {
      calls.push(call);
      if (call.url === '/api/ledger/accounts') return json(accounts);
      if (call.url.startsWith('/api/reconcile/accounts/a1/lines')) return json({ lines });
      if (call.url.startsWith('/api/reconcile/accounts/a1/status')) return json(statusResult(reconciled));
      if (call.url === '/api/reconcile/accounts/a1/finish') {
        reconciled = true;
        return json(finishedResult);
      }
      if (call.url === '/api/reconcile/accounts/a1/undo') {
        reconciled = false;
        return json(undoResult);
      }
      return json({ error: 'unexpected' }, 500);
    });
    render(<ReconcileScreen />);
    await fillStatement('75.00');

    // The status read says the period is reconciled, so the button shows.
    fireEvent.click(await screen.findByRole('button', { name: 'Undo reconciliation' }));

    const status = await screen.findByRole('status');
    expect(status.textContent).toContain('Reconciliation through Jun 30 2026 undone.');
    expect(screen.queryByRole('button', { name: 'Undo reconciliation' })).toBeNull();

    const undo = calls.find((call) => call.url === '/api/reconcile/accounts/a1/undo');
    expect(undo?.method).toBe('POST');
    expect(JSON.parse(undo?.body ?? '')).toEqual({ statementEndDate: '2026-06-30' });

    // Re-finish: tick both lines so the difference is $0.00, and the button comes back.
    fireEvent.click(screen.getByLabelText('Cleared 2026-06-05 Deposit'));
    fireEvent.click(screen.getByLabelText('Cleared 2026-06-10 Supplies'));
    fireEvent.click(screen.getByRole('button', { name: 'Finish reconciliation' }));

    await screen.findByText(/Reconciled Checking through Jun 30 2026/);
    expect(await screen.findByRole('button', { name: 'Undo reconciliation' })).toBeTruthy();
  });

  it('shows the server refusal when the undo is refused (BG-237)', async () => {
    install((call) => {
      if (call.url === '/api/ledger/accounts') return json(accounts);
      if (call.url.startsWith('/api/reconcile/accounts/a1/lines')) return json({ lines });
      if (call.url.startsWith('/api/reconcile/accounts/a1/status')) return json(statusResult(true));
      if (call.url === '/api/reconcile/accounts/a1/undo') {
        return json({ error: 'There is no reconciliation to undo.' }, 400);
      }
      return json({ error: 'unexpected' }, 500);
    });
    render(<ReconcileScreen />);
    await fillStatement('75.00');

    fireEvent.click(await screen.findByRole('button', { name: 'Undo reconciliation' }));

    const alert = await screen.findByRole('alert');
    expect(alert.textContent).toContain('There is no reconciliation to undo.');
    // The button stays: the reconciliation was not undone.
    expect(screen.getByRole('button', { name: 'Undo reconciliation' })).toBeTruthy();
  });
});
