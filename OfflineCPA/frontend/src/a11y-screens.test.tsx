import { fireEvent, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';

import { ExpensesScreen } from './features/expenses/ExpensesScreen';
import { Home } from './features/home/Home';
import { SortScreen } from './features/imports/SortScreen';
import { LedgerScreen } from './features/ledger/LedgerScreen';
import { PapersScreen } from './features/papers/PapersScreen';
import { ReportsScreen } from './features/reports/ReportsScreen';
import { SettingsScreen } from './features/settings/SettingsScreen';
import type { Route } from './shared/route';
import { brokenRules } from './test-a11y';

// One axe pass per main screen, on the state a person sees when it first fills in.
// The data below is fake and shaped like the answers each existing screen test already stubs.

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

const backupStatus = {
  folder: 'D:\\Backups', lastBackupAtUtc: '2026-11-01T08:00:00Z', reminderDays: 14,
  remindAfterUtc: null, daysSinceBackup: 18, reminderDue: true, lockedPeriodPending: null,
  sameVolumeAsBooks: false, tipDismissed: false, passphraseChangedSinceBackup: false,
};

const batches = [{ id: 'batch-1', extension: '.csv', status: 'queued' }];

const stagedRows = [
  {
    row: {
      id: 'row-1', rowNumber: 1, date: '2026-01-05', description: 'Coffee', amount: -4.5,
      balance: 10, status: 'pending', isExperimental: false, balanceCheckFailed: false, bankAccountId: 'a1',
    },
    suggestedCategoryAccountId: 'a2',
  },
];

const layoutPreview = {
  layout: { amountLayout: 'signed', debitsCarryMinus: false },
  balanceCheck: 'passed',
  balanceBacksIt: true,
  rows: [],
  balanceMeaning: 'available',
};

const accounts = [
  { accountId: 'a1', code: '1010', name: 'Checking', type: 'asset', isActive: true },
  { accountId: 'a2', code: '5000', name: 'Office supplies', type: 'expense', isActive: true },
];

const balances = [{ accountId: 'a1', code: '1010', name: 'Checking', balance: -4.5 }];

const books = {
  kinds: [],
  current: { kind: 'sole-proprietor', chartName: 'Books', accountCount: 2, taxYear: 2026, taxFormMap: null },
};

const register = {
  accountId: 'a1',
  openingBalance: 0,
  rows: [
    {
      date: '2026-01-05', reference: '1042', memo: 'Coffee', debit: null, credit: 4.5,
      balance: -4.5, entryId: 'entry-1', reversesEntryId: null,
    },
  ],
};

const report = {
  report: {
    name: 'profit-and-loss',
    title: 'Profit and loss',
    periodLabel: 'Tax year 2026 (recordkeeping support only; not tax or legal advice)',
    columns: ['Name', 'Amount'],
    rows: [['Income', '200.00'], ['Expenses', '4.50'], ['Net income', '195.50']],
  },
  warnings: [],
};

const expenses = [
  {
    id: 'e1', date: '2026-01-04', paidTo: 'Office supplies store', amount: 45.2, purpose: 'Printer paper',
    paidWith: 'businessCard', receiptKept: true, receiptPaperId: null, categoryAccountId: 'a2',
    creditAccountId: 'a1', matchedStagedRowId: null, matchedEntryId: null, personalCardChoice: null,
    sourcePaperId: null, status: 'readyToPost', postedEntryId: null,
  },
  {
    id: 'e2', date: '2026-01-09', paidTo: 'Taxi', amount: 23, purpose: 'Airport ride',
    paidWith: 'cash', receiptKept: false, receiptPaperId: null, categoryAccountId: 'a2',
    creditAccountId: null, matchedStagedRowId: null, matchedEntryId: null, personalCardChoice: null,
    sourcePaperId: null, status: 'needsPaidWith', postedEntryId: null,
  },
];

const papers = [
  {
    id: 'p1', fileName: 'statement.csv', format: 'csv', read: 'done', mask: 'done', identify: 'needsYou',
    layout: 'notReached', ready: 'notReached', suggestedKindId: 'statement', suggestedScore: 94,
    matchedTemplateName: null, status: 'Needs you', errorMessage: null,
  },
];

const attempts = {
  attempts: [
    { occurredAtUtc: '2026-12-02T10:15:00Z', adapter: 'maps-adapter', host: 'maps.example.invalid', result: 'Blocked' },
  ],
  blockedCount: 1,
  allowedCount: 0,
};

/** Answers every read the seven screens make, so each one reaches the state a person sees. */
function answer(url: string): Response | null {
  if (url === '/api/backups/status') return json(backupStatus);
  if (url === '/api/imports') return json(batches);
  if (url === '/api/imports/batch-1/rows') return json(stagedRows);
  if (url === '/api/imports/batch-1/layout-preview') return json(layoutPreview);
  if (url === '/api/imports/batch-1/import') return json({ rows: 1 });
  if (url === '/api/expenses') return json(expenses);
  if (url === '/api/ledger/accounts') return json(accounts);
  if (url === '/api/ledger/balances') return json(balances);
  if (url === '/api/books/settings') return json(books);
  if (url === '/api/ledger/opening-balances') return json({ lines: [] });
  if (url === '/api/vendors') return json({ vendors: [] });
  if (url.includes('/register')) return json(register);
  if (url.includes('format=json')) return json(report);
  if (url === '/api/papers') return json(papers);
  if (url.startsWith('/api/network/attempts')) return json(attempts);
  return null;
}

function install() {
  vi.stubGlobal(
    'fetch',
    vi.fn(async (url: string) => answer(url) ?? json({ error: 'unexpected' }, 500)),
  );
}

const routes = ['/ledger', '/expenses', '/reports', '/settings'].map(
  (path, index) => ({ path, label: path.slice(1), order: index, section: 'main', icon: () => null, component: () => null }) as Route,
);

afterEach(() => {
  vi.unstubAllGlobals();
});

describe('main screens pass the axe rules', () => {
  it('Home', async () => {
    install();
    const { container } = render(<Home routes={routes} />);
    await screen.findByText(/No backup for 18 days/);
    expect(await brokenRules(container)).toEqual([]);
  });

  it('Reports', async () => {
    install();
    const { container } = render(<ReportsScreen />);
    await screen.findByText(/Income/);
    expect(await brokenRules(container)).toEqual([]);
  });

  it('Ledger, register tab', async () => {
    install();
    const { container } = render(<LedgerScreen />);
    fireEvent.click(await screen.findByRole('tab', { name: 'Register' }));
    await screen.findByText('Coffee');
    expect(await brokenRules(container)).toEqual([]);
  });

  it('Sort and post', async () => {
    install();
    const { container } = render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    fireEvent.change(screen.getByLabelText('Bank name'), { target: { value: 'Sample Bank' } });
    fireEvent.change(screen.getByLabelText('Bank account'), { target: { value: 'a1' } });
    fireEvent.click(screen.getByRole('button', { name: 'Preview the layout' }));
    const importIt = (await screen.findByRole('button', { name: 'Looks right, import it' })) as HTMLButtonElement;
    await vi.waitFor(() => expect(importIt.disabled).toBe(false));
    fireEvent.click(importIt);
    await screen.findByText('Coffee');
    expect(await brokenRules(container)).toEqual([]);
  });

  it('Expenses', async () => {
    install();
    const { container } = render(<ExpensesScreen />);
    await screen.findByText('Taxi');
    expect(await brokenRules(container)).toEqual([]);
  });

  it('Papers', async () => {
    install();
    const { container } = render(<PapersScreen />);
    await screen.findByText('statement.csv');
    expect(await brokenRules(container)).toEqual([]);
  });

  it('Settings', async () => {
    install();
    const { container } = render(<SettingsScreen />);
    await screen.findByText('maps-adapter');
    expect(await brokenRules(container)).toEqual([]);
  });
});
