import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { Route } from '../../shared/route';
import { SortScreen } from './SortScreen';

const routes: Route[] = [
  { path: '/vault', label: 'Lock them', order: 20, step: 2, component: () => null },
];

const account = { accountId: 'cccccccc-cccc-cccc-cccc-cccccccccccc', code: '5000', name: 'Rent', balance: 0 };
const bank = { accountId: 'dddddddd-dddd-dddd-dddd-dddddddddddd', code: '1000', name: 'Checking', balance: 10 };

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

afterEach(() => {
  vi.unstubAllGlobals();
});

interface Call {
  url: string;
  method: string;
  body: unknown;
}

function install(handler: (call: Call) => Response) {
  const calls: Call[] = [];
  const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
    const method = init?.method ?? 'GET';
    const body = init?.body ? JSON.parse(String(init.body)) as unknown : null;
    const call = { url, method, body };
    calls.push(call);
    return handler(call);
  });
  vi.stubGlobal('fetch', fetchMock);
  return calls;
}

describe('SortScreen', () => {
  it('does not save a profile when the layout preview fails', async () => {
    const calls = install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 0 }]);
      if (call.url === '/api/ledger/balances') return json([bank]);
      if (call.url === '/api/imports/batch-1/layout-preview') return json({ error: 'No statement rows were found.' }, 400);
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    fireEvent.change(screen.getByLabelText('Bank name'), { target: { value: 'Sample Bank' } });
    fireEvent.change(screen.getByLabelText('Bank account'), { target: { value: bank.accountId } });
    fireEvent.click(screen.getByRole('button', { name: 'Preview the layout' }));

    expect(await screen.findByRole('alert')).toBeTruthy();
    expect(screen.getByRole('alert').textContent).toContain('No statement rows were found.');
    expect((screen.getByRole('button', { name: 'Looks right, remember it' }) as HTMLButtonElement).disabled).toBe(true);
    expect(calls.some((call) => call.method === 'PUT')).toBe(false);
    expect(calls.some((call) => call.url.endsWith('/import'))).toBe(false);
    expect(calls.find((call) => call.url.includes('layout-preview'))?.url).toBe('/api/imports/batch-1/layout-preview');
  });

  it('previews, then saves the profile and imports with the right bodies', async () => {
    const calls = install((call) => {
      if (call.url === '/api/imports' && call.method === 'GET') return json([{ id: 'batch-1', extension: '.csv', status: 0 }]);
      if (call.url === '/api/ledger/balances') return json([bank, account]);
      if (call.url === '/api/imports/batch-1/layout-preview') {
        return json({ layout: { amountLayout: 'Signed', debitsCarryMinus: false }, balanceCheck: 'Passed', balanceBacksIt: true, rows: [], balanceMeaning: 'Available' });
      }
      if (call.url === '/api/imports/profiles' && call.method === 'PUT') return json({ saved: true });
      if (call.url === '/api/imports/batch-1/import' && call.method === 'POST') return json({ rows: 1 });
      if (call.url === '/api/imports/batch-1/rows') {
        return json([{
          row: { id: 'row-1', rowNumber: 1, date: '2024-11-25', description: 'Coffee', amount: -4.5, balance: 10, status: 0, isExperimental: false, balanceCheckFailed: false },
          suggestedCategoryAccountId: account.accountId,
        }]);
      }
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    fireEvent.change(screen.getByLabelText('Bank name'), { target: { value: 'Sample Bank' } });
    fireEvent.change(screen.getByLabelText('Bank account'), { target: { value: bank.accountId } });
    fireEvent.click(screen.getByRole('button', { name: 'Preview the layout' }));
    await waitFor(() => expect((screen.getByRole('button', { name: 'Looks right, remember it' }) as HTMLButtonElement).disabled).toBe(false));
    fireEvent.click(screen.getByRole('button', { name: 'Looks right, remember it' }));

    await screen.findByText('Coffee');
    const saved = calls.find((call) => call.method === 'PUT');
    expect(saved?.url).toBe('/api/imports/profiles');
    expect(saved?.body).toEqual({
      bankName: 'Sample Bank',
      columns: {
        date: 'date',
        description: 'description',
        amount: 'amount',
        debit: null,
        credit: null,
        balance: 'balance',
        dateFormat: null,
        amountLayout: 'Signed',
        debitsCarryMinus: false,
      },
    });
    const imported = calls.find((call) => call.url === '/api/imports/batch-1/import');
    expect(imported?.body).toEqual({
      bankAccountId: bank.accountId,
      bankName: 'Sample Bank',
      layout: { amountLayout: 'Signed', debitsCarryMinus: false },
    });
    const preview = calls.find((call) => call.url.includes('layout-preview'));
    expect(preview?.url).not.toContain('Sample');
  });

  it('blocks a duplicate until Post anyway, then posts that override', async () => {
    const calls = install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 1 }]);
      if (call.url === '/api/ledger/balances') return json([account]);
      if (call.url === '/api/imports/batch-1/rows') {
        return json([{
          row: { id: 'row-9', rowNumber: 2, date: '2024-11-26', description: 'Coffee', amount: -4.5, balance: null, status: 1, isExperimental: false, balanceCheckFailed: false },
          suggestedCategoryAccountId: account.accountId,
        }]);
      }
      if (call.url === '/api/imports/rows/row-9/post') return json({ id: 'entry-1' });
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    expect(await screen.findByText('Same as the row above?')).toBeTruthy();
    const post = screen.getByRole('button', { name: 'Post row 2' }) as HTMLButtonElement;
    expect(post.disabled).toBe(true);
    fireEvent.click(screen.getByRole('checkbox', { name: 'Post anyway for row 2' }));
    expect(post.disabled).toBe(false);
    fireEvent.click(post);

    await waitFor(() => expect(calls.some((call) => call.url === '/api/imports/rows/row-9/post')).toBe(true));
    expect(calls.find((call) => call.url.endsWith('/post'))?.body).toEqual({
      categoryAccountId: account.accountId,
      allowDuplicate: true,
      reviewed: false,
    });
    expect(screen.getByText('Posted')).toBeTruthy();
  });

  it('shows a server error next to the post that failed', async () => {
    install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.ofx', status: 1 }]);
      if (call.url === '/api/ledger/balances') return json([account]);
      if (call.url === '/api/imports/batch-1/rows') {
        return json([{
          row: { id: 'row-1', rowNumber: 1, date: '2024-11-25', description: 'Coffee', amount: 8, balance: 8, status: 0, isExperimental: false, balanceCheckFailed: false },
          suggestedCategoryAccountId: account.accountId,
        }]);
      }
      if (call.url.endsWith('/post')) return json({ error: 'The category does not exist.' }, 400);
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open OFX batch' }));
    fireEvent.click(await screen.findByRole('button', { name: 'Post row 1' }));
    expect((await screen.findByRole('alert')).textContent).toContain('The category does not exist.');
  });

  it('asks before discard, and hides discard once a row is posted', async () => {
    const calls = install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 1 }]);
      if (call.url === '/api/ledger/balances') return json([account]);
      if (call.url === '/api/imports/batch-1/rows') {
        return json([{
          row: { id: 'row-1', rowNumber: 1, date: '2024-11-25', description: 'Coffee', amount: -1, balance: 1, status: 0, isExperimental: false, balanceCheckFailed: false },
          suggestedCategoryAccountId: null,
        }]);
      }
      if (call.url === '/api/imports/batch-1/discard') return json({ discarded: 1 });
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    fireEvent.click(await screen.findByRole('button', { name: 'Discard this batch' }));
    expect(screen.getByText(/Discard this batch\?/)).toBeTruthy();
    expect(calls.some((call) => call.url.endsWith('/discard'))).toBe(false);
    fireEvent.click(screen.getByRole('button', { name: 'Discard the batch' }));
    await waitFor(() => expect(calls.some((call) => call.method === 'POST' && call.url === '/api/imports/batch-1/discard')).toBe(true));
  });

  it('hides discard when a row is already posted', async () => {
    install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 1 }]);
      if (call.url === '/api/ledger/balances') return json([account]);
      if (call.url === '/api/imports/batch-1/rows') {
        return json([{
          row: { id: 'row-1', rowNumber: 1, date: '2024-11-25', description: 'Coffee', amount: -1, balance: 1, status: 2, isExperimental: false, balanceCheckFailed: false },
          suggestedCategoryAccountId: account.accountId,
        }]);
      }
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    expect(await screen.findByText('Posted')).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'Discard this batch' })).toBeNull();
  });
});
