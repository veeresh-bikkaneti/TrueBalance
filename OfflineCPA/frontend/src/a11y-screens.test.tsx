import { fireEvent, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';

import { ExpensesScreen } from './features/expenses/ExpensesScreen';
import { Home } from './features/home/Home';
import { SortScreen } from './features/imports/SortScreen';
import { LedgerScreen } from './features/ledger/LedgerScreen';
import { PapersScreen } from './features/papers/PapersScreen';
import { ReportsScreen } from './features/reports/ReportsScreen';
import { ScheduleCMapPanel } from './features/reports/ScheduleCMapPanel';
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

// Mirrors the ScheduleCMapPanel.test.tsx fixture math: 3 = 1 − 2, 5 = 3 − 4, 7 = 5 + 6,
// 29 = 7 − 28, and the tie-out walks the books to line 29 (unmapped add-back, then the
// SCHC-NONE take-out) with difference 0.00.
const scheduleCMap = {
  report: {
    name: 'schedule-c-map',
    title: 'Schedule C mapping by account',
    periodLabel: 'Tax year 2026 (recordkeeping support only; not tax or legal advice)',
    columns: ['Account', 'Account name', 'Tax line', 'Line label', 'Recorded', 'Deductible', 'Section'],
    rows: [
      ['', 'Business name', '', 'Fake Bakery LLC', '', '', 'Header'],
      ['', 'Tax year', '', '2026', '', '', 'Header'],
      ['', 'Basis as recorded; your preparer confirms line F.', '', 'Cash', '', '', 'Header'],
      ['', 'Lock status', '', 'Numbers can still change until you lock the year', '', '', 'Header'],
      ['', '', '', 'Draft line 29, before 1 unmapped account(s) ($240.00)', '', '', 'Headline'],
      ['', '', '', 'Employer payroll taxes usually go on line 23; check with your CPA.', '', '', 'Warning'],
      ['', 'Not ready for your CPA', '', '', '', '', 'Status'],
      ['5999', 'Fake Miscellaneous', '', "See what's in Fake Miscellaneous, then pick a line", '240.00', '', 'To do'],
      ['', '', '', 'Money in your bank accounts - not income or expense', '5000.00', '', 'Excluded on purpose'],
      ['', '', '', 'Money customers owe you - not on Schedule C', '750.00', '', 'Excluded on purpose'],
      ['', '', '', 'Inventory movement - counted in cost of goods sold, Part III', '4000.00', '', 'Excluded on purpose'],
      ['', '', '', 'Equipment and other asset purchases - goes to depreciation, preparer to handle', '3000.00', '', 'Excluded on purpose'],
      ['', '', '', 'Fixed assets sold or retired - preparer to handle', 'none found', '', 'Excluded on purpose'],
      ['', '', '', 'Accumulated depreciation - not on Schedule C', 'none found', '', 'Excluded on purpose'],
      ['', '', '', 'Credit card balances - not on Schedule C', '320.00', '', 'Excluded on purpose'],
      ['', '', '', 'Bills you owe - not on Schedule C', '410.00', '', 'Excluded on purpose'],
      ['', '', '', 'Payroll liabilities - not on Schedule C', 'none found', '', 'Excluded on purpose'],
      ['', '', '', 'Loan money received', 'none found', '', 'Excluded on purpose'],
      ['', '', '', 'Loan principal', '500.00', '', 'Excluded on purpose'],
      ['', '', '', 'Money you took out - not on Schedule C', '2000.00', '', 'Excluded on purpose'],
      ['', '', '', 'Money you put in - not on Schedule C', '1000.00', '', 'Excluded on purpose'],
      ['', '', '', 'Not sure what this is - not on Schedule C', 'none found', '', 'Excluded on purpose'],
      ['', 'Transfers between your own accounts are not income or expense.', '', '', '', '', 'Excluded on purpose'],
      ['4000', 'Fake Sales', 'SCHC-1', 'Line 1: Gross receipts or sales', '48000.00', '48000.00', 'Part I'],
      ['', 'Subtotal', 'SCHC-1', 'Line 1: Gross receipts or sales', '48000.00', '48000.00', 'Part I'],
      ['', '', '', 'Compare with the 1099-NEC and 1099-K forms you received.', '', '', 'Note'],
      ['', '', 'SCHC-2', 'Line 2: Returns and allowances', '', '', 'Part I'],
      ['', '', 'SCHC-3', 'Line 3: Subtract line 2 from line 1', '48000.00', '48000.00', 'Part I'],
      ['5000', 'Fake Cost of goods sold', 'SCHC-COGS', 'Line 4: Cost of goods sold (from line 42)', '12000.00', '12000.00', 'Part I'],
      ['', 'Subtotal', 'SCHC-COGS', 'Line 4: Cost of goods sold (from line 42)', '12000.00', '12000.00', 'Part I'],
      ['', '', 'SCHC-5', 'Line 5: Gross profit. Subtract line 4 from line 3', '36000.00', '36000.00', 'Part I'],
      ['4100', 'Fake Other income', 'SCHC-6', 'Line 6: Other income, including federal and state gasoline or fuel tax credit or refund', '1000.00', '1000.00', 'Part I'],
      ['', 'Subtotal', 'SCHC-6', 'Line 6: Other income, including federal and state gasoline or fuel tax credit or refund', '1000.00', '1000.00', 'Part I'],
      ['', '', 'SCHC-7', 'Line 7: Gross income. Add lines 5 and 6', '37000.00', '37000.00', 'Part I'],
      ['5800', 'Fake Flour and baking supplies', 'SCHC-22', 'Line 22: Supplies (not included in Part III)', '1500.00', '1500.00', 'Part II'],
      ['', 'Subtotal', 'SCHC-22', 'Line 22: Supplies (not included in Part III)', '1500.00', '1500.00', 'Part II'],
      ['5400', 'Fake Depreciation', 'SCHC-13', 'Line 13: Depreciation and section 179 expense deduction (not included in Part III)', '1800.00', '1800.00', 'Part II'],
      ['', 'Subtotal', 'SCHC-13', 'Line 13: Depreciation and section 179 expense deduction (not included in Part III)', '1800.00', '1800.00', 'Part II'],
      ['6410', 'Fake Wages', 'SCHC-26', 'Line 26: Wages (less employment credits)', '8000.00', '8000.00', 'Part II'],
      ['', 'Subtotal', 'SCHC-26', 'Line 26: Wages (less employment credits)', '8000.00', '8000.00', 'Part II'],
      ['', '', 'SCHC-28', 'Line 28: Total expenses before expenses for business use of home. Add lines 8 through 27b (not final)', '11420.00', '11420.00', 'Part II'],
      ['', '', 'SCHC-29', 'Line 29: Tentative profit or (loss). Subtract line 28 from line 7 (not final)', '25580.00', '25580.00', 'Part II'],
      ['6200', 'Fake Bank charges', 'SCHC-27B', 'Line 27b: Other expenses (from line 48)', '120.00', '120.00', 'Part V'],
      ['', 'Part V total - feeds line 27b', 'SCHC-27B', '', '120.00', '120.00', 'Part V'],
      [
        '',
        '',
        '',
        "Your books show $25,440.00 profit; the form shows $25,580.00 because 1 account(s) aren't on a line yet (+$240.00).",
        '',
        '',
        'Tie-out',
      ],
      ['', '', '', 'Books P&L net income for the same period (all income and expense accounts, recorded at 100%)', '25440.00', '', 'Tie-out'],
      ['', '', '', 'Add back items not on a Schedule C line yet (unmapped accounts)', '240.00', '', 'Tie-out'],
      ['', '', '', 'Take out items not on Schedule C (not deductible)', '100.00', '', 'Tie-out'],
      ['4950', 'Fake Non-business income', 'SCHC-NONE', '', '100.00', '', 'Tie-out'],
      ['', '', '', 'Line 29 per this tie-out', '25580.00', '', 'Tie-out'],
      ['', '', '', 'Difference', '0.00', '', 'Tie-out'],
      [
        '',
        '',
        '',
        'Keep receipts, invoices, deposit slips and canceled checks, generally for 3 years (IRS Pub 583). Keep employment tax records for at least 4 years after filing the 4th quarter for the year (IRS employment tax recordkeeping).',
        '',
        '',
        'Final Note',
      ],
    ],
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
  if (url === '/api/books/settings') return json({ current: { accountCount: 3 }, kinds: [] });
  if (url === '/api/vendors') return json({ vendors: [] });
  if (url.includes('/register')) return json(register);
  if (url.includes('/api/reports/schedule-c-map')) return json(scheduleCMap);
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

  it('Schedule C map panel', async () => {
    install();
    const { container } = render(<ScheduleCMapPanel query="year=2026" rangeReady={true} onError={() => {}} />);
    await screen.findByText('Fake Bakery LLC');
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
