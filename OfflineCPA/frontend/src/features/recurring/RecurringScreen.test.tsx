import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';

// eslint-disable-next-line no-restricted-imports
import { brokenRules } from '../../test-a11y';
import { RecurringScreen } from './RecurringScreen';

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
    const call = {
      url,
      method: init?.method ?? 'GET',
      body: init?.body ? JSON.parse(String(init.body)) : null,
    };
    calls.push(call);
    return handler(call);
  });
  vi.stubGlobal('fetch', fetchMock);
  return calls;
}

const accounts = [
  { accountId: 'a-bank', code: '1000', name: 'Operating Checking', type: 'asset', isActive: true },
  { accountId: 'a-card', code: '2000', name: 'Credit Card Payable', type: 'liability', isActive: true },
  { accountId: 'a-rent', code: '5700', name: 'Rent', type: 'expense', isActive: true },
  { accountId: 'a-office', code: '5600', name: 'Office Expense', type: 'expense', isActive: true },
  { accountId: 'a-util', code: '6100', name: 'Utilities', type: 'expense', isActive: true },
  { accountId: 'a-rev', code: '4000', name: 'Business Income', type: 'revenue', isActive: true },
];

const vendors = {
  vendors: [{ id: 'v-landlord', name: 'Example Landlord' }],
};

// Matches the real camelCase JSON returned by RecurringEndpoints.cs (RecurringOverviewDto)
const realOverview = {
  due: [
    {
      id: 'rec-1',
      periodKey: '2026-12',
      dueDate: '2026-12-01',
      daysLate: 26,
      payee: 'Example Landlord',
      amount: 1200,
      categoryAccountId: 'a-rent',
      moneyAccountId: 'a-bank',
      moneyIn: false,
      candidates: [
        {
          entryId: 'ent-1',
          date: '2026-12-01',
          accountName: 'Operating Checking',
          amount: -1200,
          memo: 'Example Landlord',
        },
      ],
      unpostedExpenseWarning: 'An unposted expense for this payee and amount is already on file.',
    },
    {
      id: 'rec-2',
      periodKey: '2026-12',
      dueDate: '2026-12-15',
      daysLate: 0,
      payee: 'Example Software',
      amount: 29,
      categoryAccountId: 'a-office',
      moneyAccountId: 'a-card',
      moneyIn: false,
      candidates: [],
      unpostedExpenseWarning: null,
    },
  ],
  entries: [
    {
      id: 'rec-1',
      payee: 'Example Landlord',
      moneyIn: false,
      amount: 1200,
      categoryAccountId: 'a-rent',
      moneyAccountId: 'a-bank',
      frequency: 'monthly',
      anchorDate: '2026-01-01',
      nextDate: '2026-12-01',
      stopped: false,
    },
    {
      id: 'rec-2',
      payee: 'Example Software',
      moneyIn: false,
      amount: 29,
      categoryAccountId: 'a-office',
      moneyAccountId: 'a-card',
      frequency: 'monthly',
      anchorDate: '2026-01-15',
      nextDate: '2026-12-15',
      stopped: false,
    },
  ],
  skipped: [
    {
      occurrenceId: 'occ-skip-1',
      recurringEntryId: 'rec-1',
      payee: 'Example Landlord',
      periodKey: '2026-11',
      dueDate: '2026-11-01',
    },
  ],
  recent: [
    {
      occurrenceId: 'occ-post-1',
      recurringEntryId: 'rec-1',
      payee: 'Example Landlord',
      moneyIn: false,
      periodKey: '2026-10',
      dueDate: '2026-10-01',
      state: 'posted',
      entryId: 'ent-oct',
      postedDate: '2026-10-01',
      amount: 1200,
      categoryAccountId: 'a-rent',
      moneyAccountId: 'a-bank',
      reversed: false,
    },
  ],
};

// Matches real camelCase JSON from GET /api/category-rules (CategoryRuleDto[])
const realRules = [
  {
    id: 'rule-1',
    sortOrder: 1,
    payeeContains: 'Example Vendor',
    moneyIn: false,
    categoryAccountId: 'a-office',
    moneyAccountId: 'a-bank',
    learned: false,
    createdUtc: '2026-12-01T10:00:00Z',
  },
  {
    id: 'rule-2',
    sortOrder: 2,
    payeeContains: 'Example Utility',
    moneyIn: false,
    categoryAccountId: 'a-util',
    moneyAccountId: 'a-bank',
    learned: false,
    createdUtc: '2026-12-02T10:00:00Z',
  },
  {
    id: 'rule-3',
    sortOrder: 3,
    payeeContains: 'Example Client',
    moneyIn: true,
    categoryAccountId: 'a-rev',
    moneyAccountId: 'a-bank',
    learned: true,
    createdUtc: '2026-12-03T10:00:00Z',
  },
];

describe('RecurringScreen', () => {
  it('renders due cards with late pill, validates purpose, posts via EntryChoice, and supports skip/undo', async () => {
    let overview = structuredClone(realOverview);
    const calls = install((call) => {
      if (call.url === '/api/recurring' && call.method === 'GET') return json(overview);
      if (call.url === '/api/category-rules' && call.method === 'GET') return json(realRules);
      if (call.url === '/api/ledger/accounts') return json(accounts);
      if (call.url === '/api/vendors') return json(vendors);
      if (call.url === '/api/books/settings') return json({ current: { kind: 'sole-proprietor' } });
      if (call.url === '/api/recurring/rec-1/post' && call.method === 'POST') {
        overview = { ...overview, due: overview.due.filter((d) => d.id !== 'rec-1') };
        return json({ entryId: 'ent-new', occurrenceId: 'occ-new' });
      }
      if (call.url === '/api/recurring/rec-2/skip' && call.method === 'POST') {
        overview = {
          ...overview,
          due: overview.due.filter((d) => d.id !== 'rec-2'),
          skipped: [
            ...overview.skipped,
            {
              occurrenceId: 'occ-skip-2',
              recurringEntryId: 'rec-2',
              payee: 'Example Software',
              periodKey: '2026-12',
              dueDate: '2026-12-15',
            },
          ],
        };
        return json(overview.skipped[overview.skipped.length - 1]);
      }
      if (call.url === '/api/recurring/occurrences/occ-skip-1' && call.method === 'DELETE') {
        overview = { ...overview, skipped: overview.skipped.filter((s) => s.occurrenceId !== 'occ-skip-1') };
        return json({ removed: 'occ-skip-1' });
      }
      return json({ error: 'unexpected' }, 400);
    });

    const { container } = render(<RecurringScreen />);

    expect(await screen.findByText('Due now: 2')).toBeTruthy();
    expect(screen.getByText('Due Dec 1 2026, 26 days ago')).toBeTruthy();
    expect(screen.getByText('Due first. Nothing posts by itself.')).toBeTruthy();

    // Forms start closed
    expect(screen.queryByRole('button', { name: 'Post entry' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'Save repeating entry' })).toBeNull();

    // Axe passes on initial loaded Repeating entries tab
    expect(await brokenRules(container)).toEqual([]);

    // Open Review and post on Example Landlord
    fireEvent.click(screen.getByRole('button', { name: 'Review and post Example Landlord' }));
    expect(screen.getByText(/An unposted expense for this payee and amount is already on file/)).toBeTruthy();
    expect(screen.getByText('Money posts once. How should this one be recorded?')).toBeTruthy();

    // Submit without Business purpose -> inline .err and aria-invalid="true"
    fireEvent.click(screen.getByRole('button', { name: 'Post entry' }));
    expect(screen.getByText('A business expense needs a business purpose first.')).toBeTruthy();
    expect(screen.getByLabelText('Business purpose').getAttribute('aria-invalid')).toBe('true');

    // Fill purpose, pick vendor, choose "Post new entry", and post
    fireEvent.change(screen.getByLabelText('Business purpose'), { target: { value: 'Office rent' } });
    fireEvent.change(screen.getByLabelText('1099 vendor'), { target: { value: 'v-landlord' } });
    fireEvent.click(screen.getByLabelText('Post new entry'));
    fireEvent.click(screen.getByRole('button', { name: 'Post entry' }));

    await waitFor(() => expect(screen.getByText('Posted as a balanced entry.')).toBeTruthy());
    const postCall = calls.find((c) => c.url === '/api/recurring/rec-1/post');
    expect(postCall?.body).toEqual({
      periodKey: '2026-12',
      date: '2026-12-01',
      amount: 1200,
      moneyAccountId: 'a-bank',
      categoryAccountId: 'a-rent',
      purpose: 'Office rent',
      vendorId: 'v-landlord',
      entry: { mode: 'new' },
    });

    // Skip Example Software and Undo skipped Example Landlord
    fireEvent.click(screen.getByRole('button', { name: 'Skip Example Software this time' }));
    await waitFor(() => expect(screen.getByText('Due now: 0')).toBeTruthy());
    expect(calls.some((c) => c.url === '/api/recurring/rec-2/skip')).toBe(true);

    fireEvent.click(screen.getByRole('button', { name: 'Undo skip for Example Landlord (Nov 1 2026)' }));
    await waitFor(() => expect(calls.some((c) => c.url === '/api/recurring/occurrences/occ-skip-1' && c.method === 'DELETE')).toBe(true));
  });

  it('supports editing, stopping, adding repeating entries, and editing/removing recent occurrences', async () => {
    let overview = structuredClone(realOverview);
    const calls = install((call) => {
      if (call.url === '/api/recurring' && call.method === 'GET') return json(overview);
      if (call.url === '/api/category-rules' && call.method === 'GET') return json(realRules);
      if (call.url === '/api/ledger/accounts') return json(accounts);
      if (call.url === '/api/vendors') return json(vendors);
      if (call.url === '/api/books/settings') return json({ current: { kind: 'sole-proprietor' } });
      if (call.url === '/api/recurring' && call.method === 'POST') {
        const created = {
          id: 'rec-3',
          payee: 'Example Water',
          moneyIn: false,
          amount: 45,
          categoryAccountId: 'a-util',
          moneyAccountId: 'a-bank',
          frequency: 'monthly' as const,
          anchorDate: '2026-12-20',
          nextDate: '2026-12-20',
          stopped: false,
        };
        overview = { ...overview, entries: [...overview.entries, created] };
        return json(created);
      }
      if (call.url === '/api/recurring/rec-2/stop' && call.method === 'POST') {
        overview = { ...overview, entries: overview.entries.filter((e) => e.id !== 'rec-2') };
        return json({ stopped: true, id: 'rec-2' });
      }
      if (call.url === '/api/recurring/occurrences/occ-post-1' && call.method === 'DELETE') {
        overview = { ...overview, recent: [] };
        return json({ removed: 'occ-post-1' });
      }
      return json({ error: 'unexpected' }, 400);
    });

    render(<RecurringScreen />);
    await screen.findByText('Due now: 2');

    // Add a repeating entry starts closed and uses "Choose one" placeholders
    fireEvent.click(screen.getByRole('button', { name: 'Add a repeating entry' }));
    const selects = screen.getAllByRole('combobox');
    expect(selects.some((s) => (s as HTMLSelectElement).options[0]?.textContent === 'Choose one')).toBe(true);

    fireEvent.change(screen.getByLabelText('Money in or out'), { target: { value: 'out' } });
    fireEvent.change(screen.getByLabelText('Payee'), { target: { value: 'Example Water' } });
    fireEvent.change(screen.getByLabelText('Amount ($)'), { target: { value: '45.00' } });
    fireEvent.change(screen.getByLabelText('Category'), { target: { value: 'a-util' } });
    fireEvent.change(screen.getByLabelText('Paid from (or into)'), { target: { value: 'a-bank' } });
    fireEvent.change(screen.getByLabelText('Repeats'), { target: { value: 'monthly' } });
    fireEvent.change(screen.getByLabelText('First date'), { target: { value: '2026-12-20' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save repeating entry' }));

    await waitFor(() => expect(screen.getByText('Repeating entry saved.')).toBeTruthy());
    expect(calls.find((c) => c.url === '/api/recurring' && c.method === 'POST')?.body).toEqual({
      payee: 'Example Water',
      moneyIn: false,
      amount: 45,
      categoryAccountId: 'a-util',
      moneyAccountId: 'a-bank',
      frequency: 'monthly',
      firstDate: '2026-12-20',
    });

    // Stop repeating confirm
    fireEvent.click(screen.getByRole('button', { name: 'Stop repeating Example Software' }));
    expect(screen.getByText('Stop repeating Example Software?')).toBeTruthy();
    expect(screen.getByText('Posted entries stay.')).toBeTruthy();
    const confirmBox = screen.getByRole('group', { name: 'Stop repeating Example Software' });
    fireEvent.click(within(confirmBox).getByRole('button', { name: 'Stop repeating' }));
    await waitFor(() => expect(calls.some((c) => c.url === '/api/recurring/rec-2/stop')).toBe(true));

    // Recent occurrence remove confirm
    expect(screen.getByText(/Changing the amount or date reverses the old entry/)).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: 'Remove Example Landlord (Oct 1 2026)' }));
    expect(screen.getByText('An entry this record posted is reversed once.')).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: 'Remove entry' }));
    await waitFor(() =>
      expect(calls.some((c) => c.url === '/api/recurring/occurrences/occ-post-1' && c.method === 'DELETE')).toBe(true),
    );
  });

  it('switches to Category rules tab and moves, adds, and deletes rules', async () => {
    let rules = structuredClone(realRules);
    const calls = install((call) => {
      if (call.url === '/api/recurring' && call.method === 'GET') return json(realOverview);
      if (call.url === '/api/category-rules' && call.method === 'GET') return json(rules);
      if (call.url === '/api/ledger/accounts') return json(accounts);
      if (call.url === '/api/vendors') return json(vendors);
      if (call.url === '/api/books/settings') return json({ current: { kind: 'sole-proprietor' } });
      if (call.url === '/api/category-rules/rule-2/move' && call.method === 'POST') {
        rules = [
          { ...rules[1], sortOrder: 1 },
          { ...rules[0], sortOrder: 2 },
          rules[2],
        ];
        return json(rules);
      }
      if (call.url === '/api/category-rules' && call.method === 'POST') {
        const added = {
          id: 'rule-4',
          sortOrder: 3,
          payeeContains: 'Example Courier',
          moneyIn: false,
          categoryAccountId: 'a-office',
          moneyAccountId: 'a-card',
          learned: false,
          createdUtc: '2026-12-04T10:00:00Z',
        };
        rules = [rules[0], rules[1], added, { ...rules[2], sortOrder: 4 }];
        return json(added);
      }
      if (call.url === '/api/category-rules/rule-1' && call.method === 'DELETE') {
        rules = rules.filter((r) => r.id !== 'rule-1');
        return json({ deleted: 'rule-1' });
      }
      return json({ error: 'unexpected' }, 400);
    });

    const { container } = render(<RecurringScreen />);
    await screen.findByText('Due now: 2');

    fireEvent.click(screen.getByRole('tab', { name: 'Category rules' }));
    expect(screen.getByText(/Your rules beat the last-used suggestion/)).toBeTruthy();
    expect(screen.getByText('Checked from the top. The first match wins.')).toBeTruthy();
    expect(screen.getAllByText('You added it').length).toBe(2);
    expect(screen.getByText('Learned from your last choice')).toBeTruthy();
    expect(await brokenRules(container)).toEqual([]);

    // Move up rule 2
    fireEvent.click(screen.getByRole('button', { name: 'Move up rule 2' }));
    await waitFor(() => expect(screen.getByText('Rule order updated.')).toBeTruthy());
    expect(calls.find((c) => c.url === '/api/category-rules/rule-2/move')?.body).toEqual({ up: true });

    // Add a rule
    fireEvent.click(screen.getByRole('button', { name: 'Add a rule' }));
    fireEvent.change(screen.getByLabelText('Payee contains'), { target: { value: 'Example Courier' } });
    fireEvent.change(screen.getByLabelText('Money in or out'), { target: { value: 'out' } });
    fireEvent.change(screen.getByLabelText('Category'), { target: { value: 'a-office' } });
    fireEvent.change(screen.getByLabelText('Paid from (or into)'), { target: { value: 'a-card' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save rule' }));

    await waitFor(() => expect(screen.getByText('Rule saved.')).toBeTruthy());
    expect(calls.find((c) => c.url === '/api/category-rules' && c.method === 'POST')?.body).toEqual({
      payeeContains: 'Example Courier',
      moneyIn: false,
      categoryAccountId: 'a-office',
      moneyAccountId: 'a-card',
    });

    // Delete rule confirm
    fireEvent.click(screen.getByRole('button', { name: 'Delete rule 2' }));
    expect(screen.getByText('Delete rule?')).toBeTruthy();
    expect(screen.getByText('Entries already posted keep their category.')).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: 'Delete rule' }));
    await waitFor(() => expect(calls.some((c) => c.url === '/api/category-rules/rule-1' && c.method === 'DELETE')).toBe(true));
  });

  it('hides Business purpose and 1099 vendor in household books and supports liability money accounts', async () => {
    const calls = install((call) => {
      if (call.url === '/api/recurring' && call.method === 'GET') {
        return json({
          due: [realOverview.due[1]],
          entries: [realOverview.entries[1]],
          skipped: [],
          recent: [],
        });
      }
      if (call.url === '/api/category-rules' && call.method === 'GET') return json([]);
      if (call.url === '/api/ledger/accounts') {
        return json(accounts.map((a) => ({ ...a, accountKind: null })));
      }
      if (call.url === '/api/vendors') return json({ vendors: [] });
      if (call.url === '/api/books/settings') return json({ current: { kind: 'household' } });
      if (call.url === '/api/recurring/rec-2/post' && call.method === 'POST') {
        return json({ entryId: 'ent-hh', occurrenceId: 'occ-hh' });
      }
      return json({ error: 'unexpected' }, 400);
    });

    render(<RecurringScreen />);
    await screen.findByText('Due now: 1');

    fireEvent.click(screen.getByRole('button', { name: 'Review and post Example Software' }));
    expect(screen.queryByLabelText('Business purpose')).toBeNull();
    expect(screen.queryByLabelText('1099 vendor')).toBeNull();
    // Credit Card Payable (liability, no accountKind) is available in Paid from
    const paidFrom = screen.getByLabelText('Paid from') as HTMLSelectElement;
    expect([...paidFrom.options].some((o) => o.value === 'a-card')).toBe(true);

    fireEvent.click(screen.getByRole('button', { name: 'Post entry' }));
    await waitFor(() => expect(screen.getByText('Posted as a balanced entry.')).toBeTruthy());
    expect(calls.find((c) => c.url === '/api/recurring/rec-2/post')?.body).toEqual({
      periodKey: '2026-12',
      date: '2026-12-15',
      amount: 29,
      moneyAccountId: 'a-card',
      categoryAccountId: 'a-office',
      purpose: null,
      vendorId: null,
      entry: { mode: 'new' },
    });
  });

  it('shows empty state when no entries or rules exist and highlights locked-year errors on date', async () => {
    let returnDue = false;
    install((call) => {
      if (call.url === '/api/recurring' && call.method === 'GET') {
        return json({ due: returnDue ? [realOverview.due[1]] : [], entries: [], skipped: [], recent: [] });
      }
      if (call.url === '/api/category-rules' && call.method === 'GET') return json([]);
      if (call.url === '/api/ledger/accounts') return json(accounts);
      if (call.url === '/api/vendors') return json({ vendors: [] });
      if (call.url === '/api/books/settings') return json({ current: { kind: 'household' } });
      if (call.url === '/api/recurring/rec-2/post' && call.method === 'POST') {
        return json({ error: '2025 is locked. Pick a date in an open year.' }, 400);
      }
      return json({ error: 'unexpected' }, 400);
    });

    const first = render(<RecurringScreen />);
    expect(await screen.findByText('No repeating entries or rules yet. Add your first one below.')).toBeTruthy();
    first.unmount();

    returnDue = true;
    render(<RecurringScreen />);
    await screen.findByText('Due now: 1');
    fireEvent.click(screen.getByRole('button', { name: 'Review and post Example Software' }));
    fireEvent.click(screen.getByRole('button', { name: 'Post entry' }));

    await waitFor(() => expect(screen.getByText('2025 is locked. Pick a date in an open year.')).toBeTruthy());
    expect(screen.getByLabelText('Date').getAttribute('aria-invalid')).toBe('true');
  });
});
