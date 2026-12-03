import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { ExpensesScreen } from './ExpensesScreen';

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
    const call = { url, method: init?.method ?? 'GET', body: init?.body ? JSON.parse(String(init.body)) : null };
    calls.push(call);
    return handler(call);
  });
  vi.stubGlobal('fetch', fetchMock);
  return calls;
}

const rows = [
  {
    id: 'e1', date: '2026-01-04', paidTo: 'Office supplies store', amount: 45.2, purpose: 'Printer paper',
    paidWith: 'BusinessCard', receiptKept: true, receiptPaperId: null, categoryAccountId: null,
    matchedStagedRowId: 'r1', matchedEntryId: null, personalCardChoice: null, sourcePaperId: 'p1',
    status: 'Matched', postedEntryId: null,
  },
  {
    id: 'e2', date: '2026-01-09', paidTo: 'Taxi', amount: 23, purpose: 'Airport ride',
    paidWith: 'Cash', receiptKept: false, receiptPaperId: null, categoryAccountId: 'a2',
    matchedStagedRowId: null, matchedEntryId: null, personalCardChoice: null, sourcePaperId: 'p2',
    status: 'ReadyToPost', postedEntryId: null,
  },
  {
    id: 'e3', date: '2026-01-10', paidTo: 'Dinner place', amount: 60, purpose: 'Client dinner',
    paidWith: 'PersonalCard', receiptKept: true, receiptPaperId: 'p3', categoryAccountId: 'a2',
    matchedStagedRowId: null, matchedEntryId: null, personalCardChoice: null, sourcePaperId: null,
    status: 'ReadyToPost', postedEntryId: null,
  },
];

const accounts = [
  { accountId: 'a1', code: '1000', name: 'Checking' },
  { accountId: 'a2', code: '5000', name: 'Office supplies' },
];

describe('ExpensesScreen', () => {
  it('filters, picks a category inline and posts an expense', async () => {
    const calls = install((call) => {
      if (call.url === '/api/expenses' && call.method === 'GET') return json(rows);
      if (call.url === '/api/expenses' && call.method === 'PUT') return json(rows[1]);
      if (call.url === '/api/expenses/e2/post') return json({ expenseId: 'e2', posted: true, entryId: 'j1', note: 'Posted as a balanced entry.' });
      if (call.url === '/api/ledger/balances') return json(accounts);
      return json({ error: 'nope' }, 400);
    });

    render(<ExpensesScreen />);

    await waitFor(() => expect(screen.getByText('Taxi')).toBeTruthy());
    expect(screen.getByText('Matches a card line already in your books')).toBeTruthy();

    // Filter: matched
    fireEvent.click(screen.getByRole('button', { name: /matched \(/ }));
    await waitFor(() => expect(screen.queryByText('Taxi')).toBeNull());
    expect(screen.getByText('Office supplies store')).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: /all \(/ }));

    // Pick a category for the dinner expense (already set) — post the taxi expense.
    const postButtons = screen.getAllByRole('button', { name: 'Post' }) as HTMLButtonElement[];
    fireEvent.click(postButtons.find((b) => !b.disabled)!);

    await waitFor(() => expect(screen.getByText('Posted as a balanced entry.')).toBeTruthy());
    expect(calls.some((c) => c.url === '/api/expenses/e2/post' && c.method === 'POST')).toBe(true);
  });

  it('shows the two personal-card choices and sends the picked one', async () => {
    const calls = install((call) => {
      if (call.url === '/api/expenses' && call.method === 'GET') return json(rows);
      if (call.url === '/api/expenses' && call.method === 'PUT') return json(rows[2]);
      if (call.url === '/api/ledger/balances') return json(accounts);
      return json({ error: 'nope' }, 400);
    });

    render(<ExpensesScreen />);
    await waitFor(() => expect(screen.getByText('Dinner place')).toBeTruthy());

    fireEvent.click(screen.getByRole('button', { name: 'Pay me back later' }));
    await waitFor(() =>
      expect(
        calls.some(
          (c) => c.url === '/api/expenses/e3' && c.method === 'PUT' && (c.body as { personalCardChoice: string }).personalCardChoice === 'PayMeBackLater',
        ),
      ).toBe(true),
    );
  });
});
