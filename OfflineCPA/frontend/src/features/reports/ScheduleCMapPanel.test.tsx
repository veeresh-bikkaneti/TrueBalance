import axe from 'axe-core';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';

import { ScheduleCMapPanel } from './ScheduleCMapPanel';

/**
 * Mirrors src/test-a11y.ts brokenRules: the feature import boundary forbids reaching the
 * src root from here, and the shared helper still runs over this panel in a11y-screens.test.tsx.
 * jsdom lays nothing out, so the colour contrast rule has no pixels to measure and is off.
 */
async function brokenRules(container: HTMLElement): Promise<{ id: string; help: string; nodes: number }[]> {
  const results = await axe.run(container, {
    rules: { 'color-contrast': { enabled: false } },
  });
  return results.violations.map((violation) => ({
    id: violation.id,
    help: violation.help,
    nodes: violation.nodes.length,
  }));
}

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

afterEach(() => {
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

interface Call {
  url: string;
  method: string;
  body: unknown;
}

function install(handler: (call: Call) => Response) {
  vi.stubGlobal(
    'fetch',
    vi.fn(async (url: string, init?: RequestInit) => {
      const call: Call = {
        url: String(url),
        method: init?.method ?? 'GET',
        body: typeof init?.body === 'string' ? JSON.parse(init.body) : undefined,
      };
      return handler(call);
    }),
  );
}

const COLUMNS = ['Account', 'Account name', 'Tax line', 'Line label', 'Recorded', 'Deductible', 'Section'];
const NOT_LOCKED = 'Numbers can still change until you lock the year';
const BASIS_LABEL = 'Basis as recorded; your preparer confirms line F.';
const BASIS_VALUE = 'Cash';
const PAYROLL_WARNING = 'Employer payroll taxes usually go on line 23; check with your CPA.';
const RECORDS_FOOTER =
  'Keep receipts, invoices, deposit slips and canceled checks, generally for 3 years (IRS Pub 583). Keep employment tax records for at least 4 years after filing the 4th quarter for the year (IRS employment tax recordkeeping).';

// Form labels word for word (irs.gov/pub/irs-pdf/f1040sc.pdf), as the backend emits them.
const L1 = 'Line 1: Gross receipts or sales';
const L2 = 'Line 2: Returns and allowances';
const L3 = 'Line 3: Subtract line 2 from line 1';
const L4 = 'Line 4: Cost of goods sold (from line 42)';
const L5 = 'Line 5: Gross profit. Subtract line 4 from line 3';
const L6 = 'Line 6: Other income, including federal and state gasoline or fuel tax credit or refund';
const L7 = 'Line 7: Gross income. Add lines 5 and 6';
const L13 = 'Line 13: Depreciation and section 179 expense deduction (not included in Part III)';
const L22 = 'Line 22: Supplies (not included in Part III)';
const L23 = 'Line 23: Taxes and licenses';
const L26 = 'Line 26: Wages (less employment credits)';
const L27B = 'Line 27b: Other expenses (from line 48)';
const L28 = 'Line 28: Total expenses before expenses for business use of home. Add lines 8 through 27b';
const L29 = 'Line 29: Tentative profit or (loss). Subtract line 28 from line 7';

// Line math shared by the fixture and the assertions, so the two cannot drift apart:
// 3 = 1 − 2, 5 = 3 − 4, 7 = 5 + 6, 28 = lines 8..27b, 29 = 7 − 28, tie-out difference 0.00.
const LINE1 = 48000;
const LINE4 = 12000;
const LINE6 = 1000;
const LINE3 = LINE1; // line 2 has no activity in the fixture
const LINE5 = LINE3 - LINE4;
const LINE7 = LINE5 + LINE6;
const SUPPLIES = 1500;
const DEPRECIATION = 1800;
const WAGES = 8000;
const PARTV = 120;
const LINE28 = SUPPLIES + DEPRECIATION + WAGES + PARTV;
const LINE29 = LINE7 - LINE28;
const UNMAPPED = 240;
/**
 * Revenue mapped to SCHC-NONE on purpose: it is in the books' profit but not on the form,
 * so the tie-out takes it out. The take-out step and its listing appear in both states.
 */
const TAKEOUT = 100;
const TAKE_OUT_STEP = 'Take out items not on Schedule C (not deductible)';
const LISTED_CODE = '4950';
const LISTED_NAME = 'Fake Non-business income';
/** Books net income includes the unmapped account and the SCHC-NONE revenue; the form path has neither. */
const BOOK_NET_DRAFT = LINE1 + LINE6 + TAKEOUT - (LINE4 + LINE28 + UNMAPPED);
const BOOK_NET_READY = LINE1 + LINE6 + TAKEOUT - (LINE4 + LINE28);
const fmt = (n: number) => n.toFixed(2);
const money = (n: number) => `$${fmt(n).replace(/\B(?=(\d{3})+(?!\d))/g, ',')}`;

const DRAFT_HEADLINE = `Draft line 29, before 1 unmapped account(s) (${money(UNMAPPED)})`;
const READY_HEADLINE = `Line 29: ${money(LINE29)}`;
// The sentence follows the approved template: meals and unmapped clauses only, each
// dropped when its amount is 0. The not-on-Schedule-C take-out lives in the step rows.
const TIE_SENTENCE = `Your books show ${money(BOOK_NET_DRAFT)} profit; the form shows ${money(LINE29)} because 1 account(s) aren't on a line yet (+${money(UNMAPPED)}).`;
const READY_TIE_SENTENCE = `Your books show ${money(BOOK_NET_READY)} profit; the form shows ${money(LINE29)}.`;

/**
 * The kind-based excluded list, always emitted in this order with these exact labels;
 * cell[4] carries an amount or "none found" (no activity in the category).
 */
const EXCLUDED_ROWS: string[][] = [
  ['', '', '', 'Money in your bank accounts - not income or expense', '5000.00', '', 'Excluded on purpose'],
  ['', '', '', 'Money customers owe you - not on Schedule C', '750.00', '', 'Excluded on purpose'],
  ['', '', '', 'Inventory movement - counted in cost of goods sold, Part III', '4000.00', '', 'Excluded on purpose'],
  [
    '',
    '',
    '',
    'Equipment and other asset purchases - goes to depreciation, preparer to handle',
    '3000.00',
    '',
    'Excluded on purpose',
  ],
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
];
const EXCLUDED_AMOUNTS = EXCLUDED_ROWS.map((row) => row[4]).filter((amount) => amount !== 'none found');
const EXCLUDED_TOTAL = EXCLUDED_AMOUNTS.reduce((total, amount) => total + Number.parseFloat(amount), 0).toFixed(2);
const EXCLUDED_COUNT = EXCLUDED_AMOUNTS.length;

/** Fake rows shaped exactly like the backend contract; every name is "Fake ...". */
function mapRows(
  options: {
    readiness?: string;
    lockValue?: string;
    difference?: string;
    causes?: string[][];
    headline?: string | null;
    warning?: boolean;
  } = {},
): string[][] {
  const readiness = options.readiness ?? 'Not ready for your CPA';
  const ready = readiness === 'Ready for your CPA';
  // Draft while any account is unmapped: muted headline and " (not final)" on lines 28/29.
  const draft = !ready;
  const notFinal = draft ? ' (not final)' : '';
  const unmapped = draft ? UNMAPPED : 0;
  const bookNet = LINE1 + LINE6 + TAKEOUT - (LINE4 + LINE28 + unmapped);
  const headline =
    options.headline === undefined ? (draft ? DRAFT_HEADLINE : READY_HEADLINE) : options.headline;

  const rows: string[][] = [
    ['', 'Business name', '', 'Fake Bakery LLC', '', '', 'Header'],
    ['', 'Tax year', '', '2026', '', '', 'Header'],
    // Header rows carry the field in cell 1 and the value in cell 3, like Business name.
    ['', BASIS_LABEL, '', BASIS_VALUE, '', '', 'Header'],
    ['', 'Lock status', '', options.lockValue ?? NOT_LOCKED, '', '', 'Header'],
  ];
  if (headline !== null) rows.push(['', '', '', headline, '', '', 'Headline']);
  if (options.warning ?? true) rows.push(['', '', '', PAYROLL_WARNING, '', '', 'Warning']);
  rows.push(['', readiness, '', '', '', '', 'Status']);
  if (draft) {
    rows.push([
      '5999',
      'Fake Miscellaneous',
      '',
      "See what's in Fake Miscellaneous, then pick a line",
      fmt(UNMAPPED),
      '',
      'To do',
    ]);
  }
  rows.push(
    // Excluded on purpose: the kind-based list, always in this order, each row with an
    // amount or "none found" (no activity in the category), then the transfers note.
    ...EXCLUDED_ROWS,
    ['', 'Transfers between your own accounts are not income or expense.', '', '', '', '', 'Excluded on purpose'],
    // Part I, in form order: account rows, subtotals, computed lines 3, 5 and 7.
    ['4000', 'Fake Sales', 'SCHC-1', L1, fmt(LINE1), fmt(LINE1), 'Part I'],
    ['', 'Subtotal', 'SCHC-1', L1, fmt(LINE1), fmt(LINE1), 'Part I'],
    ['', '', '', 'Compare with the 1099-NEC and 1099-K forms you received.', '', '', 'Note'],
    ['', '', 'SCHC-2', L2, '', '', 'Part I'],
    ['', '', 'SCHC-3', L3, fmt(LINE3), fmt(LINE3), 'Part I'],
    ['5000', 'Fake Cost of goods sold', 'SCHC-COGS', L4, fmt(LINE4), fmt(LINE4), 'Part I'],
    ['', 'Subtotal', 'SCHC-COGS', L4, fmt(LINE4), fmt(LINE4), 'Part I'],
    ['', '', '', 'Line 4 equals line 42. If you keep inventory, fill in Part III below; until then this is what you posted.', '', '', 'Note'],
    ['', '', 'SCHC-5', L5, fmt(LINE5), fmt(LINE5), 'Part I'],
    ['4100', 'Fake Other income', 'SCHC-6', L6, fmt(LINE6), fmt(LINE6), 'Part I'],
    ['', 'Subtotal', 'SCHC-6', L6, fmt(LINE6), fmt(LINE6), 'Part I'],
    ['', '', 'SCHC-7', L7, fmt(LINE7), fmt(LINE7), 'Part I'],
    // Part II: line 26 has activity and line 23 does not, so the payroll warning applies.
    ['5800', 'Fake Flour and baking supplies', 'SCHC-22', L22, fmt(SUPPLIES), fmt(SUPPLIES), 'Part II'],
    ['', 'Subtotal', 'SCHC-22', L22, fmt(SUPPLIES), fmt(SUPPLIES), 'Part II'],
    ['5400', 'Fake Depreciation', 'SCHC-13', L13, fmt(DEPRECIATION), fmt(DEPRECIATION), 'Part II'],
    ['', 'Subtotal', 'SCHC-13', L13, fmt(DEPRECIATION), fmt(DEPRECIATION), 'Part II'],
    [
      '',
      '',
      '',
      'Book depreciation from your books; your preparer figures tax depreciation on Form 4562.',
      '',
      '',
      'Note',
    ],
    ['', '', 'SCHC-23', L23, '', '', 'Part II'],
    ['6410', 'Fake Wages', 'SCHC-26', L26, fmt(WAGES), fmt(WAGES), 'Part II'],
    ['', 'Subtotal', 'SCHC-26', L26, fmt(WAGES), fmt(WAGES), 'Part II'],
    ['', '', '', "Don't include pay to yourself.", '', '', 'Note'],
    ['', 'Subtotal', 'SCHC-27B', L27B, fmt(PARTV), fmt(PARTV), 'Part II'],
    ['', '', 'SCHC-28', `${L28}${notFinal}`, fmt(LINE28), fmt(LINE28), 'Part II'],
    ['', '', 'SCHC-29', `${L29}${notFinal}`, fmt(LINE29), fmt(LINE29), 'Part II'],
    [
      '',
      '',
      '',
      'Line 30 (home office) and line 31 are completed on the return by your preparer.',
      '',
      '',
      'Note',
    ],
    // Part V itemizes the 27b accounts; the total feeds line 27b (line 48).
    ['6200', 'Fake Bank charges', 'SCHC-27B', L27B, fmt(PARTV), fmt(PARTV), 'Part V'],
    ['', 'Part V total - feeds line 27b', 'SCHC-27B', '', fmt(PARTV), fmt(PARTV), 'Part V'],
    // Tie-out: the plain sentence tops the box, then the steps; the difference is 0.00.
    ['', '', '', draft ? TIE_SENTENCE : READY_TIE_SENTENCE, '', '', 'Tie-out'],
    [
      '',
      '',
      '',
      'Books P&L net income for the same period (all income and expense accounts, recorded at 100%)',
      fmt(bookNet),
      '',
      'Tie-out',
    ],
    ['', '', '', 'Add back the non-deductible share of meals (usually 50%; 80% for DOT hours-of-service workers; preparer confirms)', '0.00', '', 'Tie-out'],
  );
  if (draft) {
    rows.push(['', '', '', 'Add back items not on a Schedule C line yet (unmapped accounts)', fmt(UNMAPPED), '', 'Tie-out']);
  }
  // The not-on-Schedule-C take-out step, then one row per listed account (SCHC-NONE in cell 2).
  rows.push(['', '', '', TAKE_OUT_STEP, fmt(TAKEOUT), '', 'Tie-out']);
  rows.push([LISTED_CODE, LISTED_NAME, 'SCHC-NONE', '', fmt(TAKEOUT), '', 'Tie-out']);
  rows.push(
    ['', '', '', 'Line 29 per this tie-out', fmt(LINE29), '', 'Tie-out'],
    ['', '', '', 'Line 29 on the report above (form path)', fmt(LINE29), '', 'Tie-out'],
    ['', '', '', 'Difference', options.difference ?? '0.00', '', 'Tie-out'],
    ...(options.causes ?? []),
    [
      '',
      '',
      '',
      'Meals are recorded at 100%; the deductible column shows the 50% share (IRS Pub 463, Schedule C line 24b); preparer to confirm.',
      '',
      '',
      'Note',
    ],
    ['', '', '', RECORDS_FOOTER, '', '', 'Final Note'],
  );
  return rows;
}

const mapResult = (rows: string[][]) => ({
  report: {
    name: 'schedule-c-map',
    title: 'Schedule C mapping by account',
    periodLabel: 'Tax year 2026 (recordkeeping support only; not tax or legal advice)',
    columns: COLUMNS,
    rows,
  },
  warnings: [],
});

/** The drill-down route answers with the ReportData shape directly, not wrapped. */
const drillResult = {
  name: 'schedule-c-map-drill-down',
  title: 'Schedule C line SCHC-22 drill-down',
  periodLabel: 'Tax year 2026',
  columns: ['Date', 'Entry', 'Memo', 'Account', 'Account name', 'Debit', 'Credit', 'Reference', 'Status', 'Reverses'],
  rows: [
    ['2026-02-14', 'entry-1', 'Fake masked memo', '5800', 'Fake Flour and baking supplies', '620.00', '', 'ref-1', 'Posted', ''],
    ['2026-05-02', 'entry-2', 'Fake masked memo', '5800', 'Fake Flour and baking supplies', '480.00', '', 'ref-2', 'Posted', ''],
  ],
};

function installMap(rows: string[][], calls?: Call[]) {
  install((call) => {
    calls?.push(call);
    if (call.url.includes('/api/reports/schedule-c-map/drill-down')) return json(drillResult);
    if (call.url.includes('/api/reports/schedule-c-map') && call.url.includes('format=json')) return json(mapResult(rows));
    if (call.url.includes('format=csv')) {
      return json({
        savedTo: 'C:/Users/veere/Documents/TrueBalance/Exports/schedule-c-map.csv',
        fileName: 'schedule-c-map.csv',
      });
    }
    return json({ error: 'nope' }, 400);
  });
}

function renderPanel(query = 'year=2026') {
  return render(<ScheduleCMapPanel query={query} rangeReady={true} onError={() => {}} />);
}

describe('ScheduleCMapPanel', () => {
  it('shows the check-before-your-CPA reading list with IRS links', async () => {
    installMap(mapRows());
    renderPanel();
    const list = within(await screen.findByRole('group', { name: 'Check before your CPA' }));
    expect(list.getAllByRole('checkbox').length).toBe(4);
    const links = list.getAllByRole('link').map((link) => link.getAttribute('href'));
    expect(links).toEqual([
      'https://www.irs.gov/instructions/i1040sc',
      'https://www.irs.gov/instructions/i1040sc',
      'https://www.irs.gov/publications/p463',
      'https://www.irs.gov/instructions/i1040sc',
    ]);
    expect(list.getByText('Ticks are not saved and change no totals.', { exact: false })).toBeTruthy();
    expect(list.queryByText(/Personal charges/)).toBeNull();
    // TD-041: the two kinds of sales tax are treated differently, so the hint names both.
    expect(list.getByText(/imposed on the buyer.*2260 Sales Tax Payable.*as the seller.*line 23.*allowed to keep is income \(Schedule C line 6\)/)).toBeTruthy();
  });

  it('renders the sections from the API rows', async () => {
    installMap(mapRows());
    renderPanel();
    expect(await screen.findByText('Fake Bakery LLC')).toBeTruthy();

    // Heading, lede and the readiness pill.
    expect(screen.getByRole('heading', { name: 'Reports · Schedule C map' })).toBeTruthy();
    const readinessPill = screen.getAllByText('Not ready for your CPA').find((el) => el.className.includes('scm-pill'));
    expect(readinessPill?.className).toContain('warn');

    // The draft headline renders at the top of the panel in the muted style.
    const headline = screen.getByText(DRAFT_HEADLINE);
    expect(headline.className).toContain('scm-headline');
    expect(headline.className).toContain('scm-muted');

    // The payroll warning row renders with the visible warning style.
    expect(screen.getByText(PAYROLL_WARNING).className).toContain('reports-warn');

    // The lock warning banner carries the exact not-locked sentence.
    expect(screen.getByRole('status').textContent).toContain(NOT_LOCKED);

    // Header facts: the basis row's field is the preparer sentence (rendered once, as the
    // term), and the basis pill shows the row's value like the other header facts.
    expect(screen.getAllByText(BASIS_LABEL).length).toBe(1);
    expect(screen.getAllByText(BASIS_VALUE).length).toBe(2);
    const basisPill = screen.getAllByText(BASIS_VALUE).find((el) => el.className.includes('scm-pill'));
    expect(basisPill?.className).toContain('info');
    expect(screen.getByText('Lock status')).toBeTruthy();

    // Stat strip: line 29 from the SCHC-29 row, the to-do and left-out totals summed.
    // Only excluded rows with a real amount count; "none found" rows do not.
    expect(screen.getByText('Line 29 · tentative profit')).toBeTruthy();
    expect(screen.getByText('Not on a tax line yet (1 account)')).toBeTruthy();
    expect(screen.getByText(`Left out on purpose (${EXCLUDED_COUNT} items)`)).toBeTruthy();
    expect(screen.getAllByText(fmt(LINE29)).length).toBeGreaterThan(0);
    expect(screen.getAllByText(EXCLUDED_TOTAL).length).toBeGreaterThan(0);

    // To do panel: the unmapped account as a drill trigger, its guidance text, the amount
    // and the Assign a line button.
    const todoTrigger = screen.getByRole('button', { name: 'Fake Miscellaneous' });
    const todoRow = todoTrigger.closest('tr') as HTMLElement;
    expect(within(todoRow).getByText("See what's in Fake Miscellaneous, then pick a line")).toBeTruthy();
    expect(within(todoRow).getByText(fmt(UNMAPPED))).toBeTruthy();
    expect(within(todoRow).getByRole('button', { name: /Assign a line/ })).toBeTruthy();

    // Excluded-on-purpose panel: all 14 kind-based rows render with their amount or
    // "none found", plus the transfers note.
    for (const row of EXCLUDED_ROWS) {
      const rowEl = screen.getByText(row[3]).closest('tr') as HTMLElement;
      expect(within(rowEl).getByText(row[4])).toBeTruthy();
    }
    expect(screen.getByText('Transfers between your own accounts are not income or expense.')).toBeTruthy();

    // Worksheet: section headers, line label rows, indented account rows, bold subtotals,
    // dimmed empty lines, computed lines with their amounts (never drill triggers),
    // muted draft lines and small notes under their lines.
    expect(screen.getByText('Part I').closest('tr')?.className).toContain('scm-sec');
    expect(screen.getByText('Part V').closest('tr')?.className).toContain('scm-sec');
    const lineTrigger = screen.getByRole('button', { name: L22 });
    expect(lineTrigger.closest('tr')?.className).toContain('scm-ln');
    const accountTrigger = screen.getByRole('button', { name: 'Fake Flour and baking supplies' });
    expect(accountTrigger.closest('td')?.className).toContain('scm-ind');
    expect(screen.getByText(`${L22} · Subtotal`).closest('tr')?.className).toContain('scm-sub');
    expect(screen.getByText(L2).closest('tr')?.className).toContain('scm-empty');
    expect(screen.getByText(L23).closest('tr')?.className).toContain('scm-empty');

    // Computed lines 3, 5 and 7 render their amounts in the calc style and are not
    // drill triggers (the drill-down route rejects computed line ids).
    for (const [label, amount] of [
      [L3, fmt(LINE3)],
      [L5, fmt(LINE5)],
      [L7, fmt(LINE7)],
    ] as const) {
      const computedRow = screen.getByText(label).closest('tr') as HTMLElement;
      expect(computedRow.className).toContain('scm-calc');
      expect(within(computedRow).getAllByText(amount).length).toBe(2);
      expect(within(computedRow).queryByRole('button')).toBeNull();
    }

    const line29Row = screen.getByText(`${L29} (not final)`).closest('tr');
    expect(line29Row?.className).toContain('scm-calc');
    expect(line29Row?.className).toContain('scm-draft');
    expect(screen.getByText(`${L28} (not final)`).closest('tr')?.className).toContain('scm-draft');
    expect(screen.getByText('Part V total - feeds line 27b').closest('tr')?.className).toContain('scm-total');
    expect(screen.getByText('Compare with the 1099-NEC and 1099-K forms you received.').closest('tr')?.className).toContain('scm-note');
    expect(screen.getByText(/Line 4 equals line 42/).closest('tr')?.className).toContain('scm-note');
    expect(screen.getByText(/Book depreciation from your books/).closest('tr')?.className).toContain('scm-note');
    expect(screen.getByText("Don't include pay to yourself.").closest('tr')?.className).toContain('scm-note');

    // Tie-out: the plain sentence tops the box, then the steps; Difference 0.00 styled ok.
    expect(screen.getByText(TIE_SENTENCE).className).toContain('scm-tiesentence');
    expect(screen.getByText(/Books P&L net income for the same period/)).toBeTruthy();
    expect(screen.getByText('Difference').closest('tr')?.className).toContain('scm-ok');
    expect(screen.getByText('Difference 0.00').className).toContain('ok');

    // Records footer above the action bar, with the persistent disclaimer intact.
    expect(screen.getByText(RECORDS_FOOTER)).toBeTruthy();
    expect(screen.getByRole('button', { name: 'Download CSV' })).toBeTruthy();
    expect(screen.getByText('Recordkeeping support only, not tax advice.')).toBeTruthy();
  });

  it('passes the axe rules', async () => {
    installMap(mapRows());
    const { container } = renderPanel();
    await screen.findByText('Fake Bakery LLC');
    expect(await brokenRules(container)).toEqual([]);
  });

  it('passes the axe rules with the drill-down open', async () => {
    installMap(mapRows());
    const { container } = renderPanel();
    await screen.findByText('Fake Bakery LLC');
    fireEvent.click(screen.getByRole('button', { name: L22 }));
    await screen.findAllByText('Fake masked memo');
    expect(await brokenRules(container)).toEqual([]);
  });

  it('opens the drill-down with Enter and closes it with Escape, returning focus to the trigger', async () => {
    const calls: Call[] = [];
    installMap(mapRows(), calls);
    renderPanel();
    await screen.findByText('Fake Bakery LLC');

    const trigger = screen.getByRole('button', { name: L22 });
    trigger.focus();
    expect(document.activeElement).toBe(trigger);

    fireEvent.keyDown(trigger, { key: 'Enter' });

    expect(await screen.findByRole('region')).toBeTruthy();
    expect(trigger.getAttribute('aria-expanded')).toBe('true');
    await screen.findAllByText('Fake masked memo');
    expect(
      calls.some(
        (call) =>
          call.url.includes('/api/reports/schedule-c-map/drill-down') &&
          call.url.includes('line=SCHC-22') &&
          call.url.includes('year=2026'),
      ),
    ).toBe(true);

    fireEvent.keyDown(document.body, { key: 'Escape' });

    expect(screen.queryByRole('region')).toBeNull();
    expect(trigger.getAttribute('aria-expanded')).toBe('false');
    expect(document.activeElement).toBe(trigger);
  });

  it('opens the drill-down on click with the line param, shows the transactions, and closes with the close button', async () => {
    const calls: Call[] = [];
    installMap(mapRows(), calls);
    renderPanel();
    await screen.findByText('Fake Bakery LLC');

    fireEvent.click(screen.getByRole('button', { name: L22 }));
    await screen.findAllByText('Fake masked memo');
    const drillCall = calls.find((call) => call.url.includes('/api/reports/schedule-c-map/drill-down'));
    expect(drillCall?.url).toContain('line=SCHC-22');
    expect(drillCall?.url).toContain('year=2026');
    expect(screen.getByText('Schedule C line SCHC-22 drill-down')).toBeTruthy();

    fireEvent.click(screen.getByRole('button', { name: 'Close' }));
    expect(screen.queryByRole('region')).toBeNull();
    expect(screen.queryByText('Fake masked memo')).toBeNull();
  });

  it('opens an account row drill-down with the account param', async () => {
    const calls: Call[] = [];
    installMap(mapRows(), calls);
    renderPanel();
    await screen.findByText('Fake Bakery LLC');

    fireEvent.click(screen.getByRole('button', { name: 'Fake Flour and baking supplies' }));
    await screen.findAllByText('Fake masked memo');
    const drillCall = calls.find((call) => call.url.includes('/api/reports/schedule-c-map/drill-down'));
    expect(drillCall?.url).toContain('account=5800');
  });

  it('shows where the CSV was saved and never creates a blob URL (BG-149)', async () => {
    const createObjectURL = vi.fn(() => 'blob:fake');
    Object.assign(URL, { createObjectURL, revokeObjectURL: vi.fn() });
    const calls: Call[] = [];
    installMap(mapRows(), calls);
    renderPanel();
    await screen.findByText('Fake Bakery LLC');

    fireEvent.click(screen.getByRole('button', { name: 'Download CSV' }));

    await waitFor(() => {
      expect(
        calls.some((call) => call.url.includes('/api/reports/schedule-c-map?') && call.url.includes('format=csv')),
      ).toBe(true);
    });
    expect(createObjectURL).not.toHaveBeenCalled();
    // The lock banner also carries role="status", so pick the saved-path note out of the list.
    const statuses = await screen.findAllByRole('status');
    const saved = statuses.find((el) => el.textContent?.includes('Saved to'));
    expect(saved?.textContent).toContain('Saved to C:/Users/veere/Documents/TrueBalance/Exports/schedule-c-map.csv');
    expect(screen.getByRole('button', { name: 'Open folder' })).toBeTruthy();
  });

  it('renders the not-ready and non-zero-difference states with warn and bad styling plus the causing accounts', async () => {
    installMap(
      mapRows({
        difference: '240.00',
        // A difference cause resolves outside the form order, so cell 2 is not SCHC-NONE.
        causes: [['5999', 'Fake Miscellaneous', 'SCHC-30', '', '240.00', '', 'Tie-out']],
      }),
    );
    renderPanel();
    await screen.findByText('Fake Bakery LLC');

    const readinessPill = screen.getAllByText('Not ready for your CPA').find((el) => el.className.includes('scm-pill'));
    expect(readinessPill?.className).toContain('warn');

    const differencePill = screen.getByText('Difference 240.00');
    expect(differencePill.className).toContain('scm-pill');
    expect(differencePill.className).toContain('bad');
    expect(screen.getByText('Difference').closest('tr')?.className).toContain('scm-bad');

    // The causing account is listed in red under the tie-out.
    const causeNames = screen.getAllByText('Fake Miscellaneous');
    expect(causeNames.some((el) => el.closest('tr')?.className.includes('scm-bad'))).toBe(true);
  });

  it('renders the not-on-Schedule-C take-out step and its listed account in the tie-out box', async () => {
    installMap(mapRows());
    renderPanel();
    await screen.findByText('Fake Bakery LLC');

    // The take-out step renders as a normal step with its amount.
    const stepRow = screen.getByText(TAKE_OUT_STEP).closest('tr') as HTMLElement;
    expect(within(stepRow).getByText(fmt(TAKEOUT))).toBeTruthy();

    // The listed SCHC-NONE account renders directly under the step, in normal styling —
    // it is a listing, not a red difference cause, and it shows even though the difference is 0.00.
    const listingRow = screen.getByText(LISTED_NAME).closest('tr') as HTMLElement;
    expect(listingRow.previousElementSibling).toBe(stepRow);
    expect(listingRow.className).not.toContain('scm-bad');
    expect(within(listingRow).getByText(LISTED_CODE)).toBeTruthy();
    expect(within(listingRow).getByText(fmt(TAKEOUT))).toBeTruthy();
    expect(screen.getByText('Difference 0.00').className).toContain('ok');
  });

  it('shows the ready pill, a plain headline and no lock banner when the year is locked and every account is mapped', async () => {
    installMap(mapRows({ readiness: 'Ready for your CPA', lockValue: 'The year is locked' }));
    renderPanel();
    await screen.findByText('Fake Bakery LLC');

    const readyPill = screen.getAllByText('Ready for your CPA').find((el) => el.className.includes('scm-pill'));
    expect(readyPill?.className).toContain('ok');
    expect(screen.queryByRole('status')).toBeNull();

    // The ready headline renders plain, and lines 28/29 carry no draft styling.
    const headline = screen.getByText(READY_HEADLINE);
    expect(headline.className).toContain('scm-headline');
    expect(headline.className).not.toContain('scm-muted');
    expect(screen.getByText(L29).closest('tr')?.className).not.toContain('scm-draft');
    expect(screen.queryByText(/\(not final\)/)).toBeNull();
    expect(screen.getByText(READY_TIE_SENTENCE).className).toContain('scm-tiesentence');

    expect(screen.getByText('Every account with activity is on a tax line.')).toBeTruthy();
  });

  it('renders no warning row when the backend sends none', async () => {
    installMap(mapRows({ warning: false }));
    renderPanel();
    await screen.findByText('Fake Bakery LLC');
    expect(screen.queryByText(PAYROLL_WARNING)).toBeNull();
  });

  it('opens the to-do drill-down first on click and continues to the mapping flow when it closes', async () => {
    window.location.hash = '';
    const calls: Call[] = [];
    installMap(mapRows(), calls);
    renderPanel();
    await screen.findByText('Fake Bakery LLC');

    fireEvent.click(screen.getByRole('button', { name: /Assign a line/ }));

    // The drill-down for that account opens first; the mapping flow has not run yet.
    expect(await screen.findByRole('region')).toBeTruthy();
    await screen.findAllByText('Fake masked memo');
    expect(window.location.hash).not.toBe('#/ledger');
    const drillCall = calls.find((call) => call.url.includes('/api/reports/schedule-c-map/drill-down'));
    expect(drillCall?.url).toContain('account=5999');
    expect(drillCall?.url).toContain('year=2026');

    // Closing the drill-down continues to the existing mapping flow.
    fireEvent.click(screen.getByRole('button', { name: 'Close' }));
    expect(screen.queryByRole('region')).toBeNull();
    expect(window.location.hash).toBe('#/ledger');
  });

  it('opens the to-do drill-down with Enter and continues to the mapping flow on Escape, returning focus', async () => {
    window.location.hash = '';
    installMap(mapRows());
    renderPanel();
    await screen.findByText('Fake Bakery LLC');

    const trigger = screen.getByRole('button', { name: 'Fake Miscellaneous' });
    trigger.focus();
    expect(document.activeElement).toBe(trigger);

    fireEvent.keyDown(trigger, { key: 'Enter' });

    expect(await screen.findByRole('region')).toBeTruthy();
    expect(trigger.getAttribute('aria-expanded')).toBe('true');
    await screen.findAllByText('Fake masked memo');
    expect(window.location.hash).not.toBe('#/ledger');

    fireEvent.keyDown(document.body, { key: 'Escape' });

    expect(screen.queryByRole('region')).toBeNull();
    expect(trigger.getAttribute('aria-expanded')).toBe('false');
    expect(document.activeElement).toBe(trigger);
    expect(window.location.hash).toBe('#/ledger');
  });
});

describe('Schedule C map panel styles', () => {
  // Vitest replaces CSS imports with an empty module, so the stylesheets are read from disk
  // the same way contrast.test.ts reads theme.css.
  type NodeFileSystem = { readFileSync: (path: string, encoding: 'utf8') => string };
  type NodeRuntime = { cwd: () => string; getBuiltinModule: (id: string) => unknown };

  const nodeRuntime = (globalThis as unknown as { process?: NodeRuntime }).process;

  function readStylesheet(relativePath: string): string {
    const fileSystem = nodeRuntime?.getBuiltinModule('node:fs') as NodeFileSystem | undefined;
    const root = nodeRuntime?.cwd();
    if (fileSystem === undefined || root === undefined) {
      throw new Error('stylesheets are read from disk, so these tests need Node through Vitest');
    }
    return fileSystem.readFileSync(`${root}/${relativePath}`, 'utf8');
  }

  it('keeps every scm- rule on var(--...) theme tokens, so prefers-color-scheme:dark applies automatically', () => {
    const css = readStylesheet('src/features/reports/reports.css');
    const theme = readStylesheet('src/shared/theme.css');
    const themeTokens = new Set([...theme.matchAll(/--([\w-]+)\s*:/g)].map((match) => match[1]));

    // Leaf rule blocks with their selectors; media-query wrappers never match, their inner rules do.
    const rules = [...css.replace(/\/\*[\s\S]*?\*\//g, '').matchAll(/([^{}]+)\{([^{}]*)\}/g)].map((match) => ({
      selector: match[1].trim(),
      body: match[2],
    }));
    const scmRules = rules.filter((rule) => rule.selector.includes('.scm'));
    expect(scmRules.length).toBeGreaterThan(10);

    // Properties that carry a color must come from a theme token; reset keywords carry none.
    const colorProperty =
      /^(color|background|background-color|border|border-color|border-(top|bottom|left|right)(-color)?|outline|outline-color|box-shadow|fill|stroke|caret-color|text-decoration-color)$/;
    const colorlessValue = /^(0|none|transparent|inherit|currentcolor)$/i;
    for (const rule of scmRules) {
      for (const declaration of rule.body.split(';')) {
        const [property, value] = declaration.split(':').map((part) => part?.trim());
        if (!property || !value) continue;
        expect(value, `${rule.selector} { ${property}: ${value} } hardcodes a color`).not.toMatch(
          /#[0-9a-fA-F]{3,8}\b|rgba?\(|hsla?\(/,
        );
        if (colorProperty.test(property) && !colorlessValue.test(value)) {
          expect(value, `${rule.selector} { ${property}: ${value} } should come from a theme token`).toContain('var(--');
        }
        for (const token of value.matchAll(/var\(--([\w-]+)\)/g)) {
          expect(themeTokens.has(token[1]), `${rule.selector} uses --${token[1]}, which theme.css does not define`).toBe(true);
        }
      }
    }
  });
});

describe('Schedule C Part IV (TD-083)', () => {
  it('shows line 44 from the trip log and saves the typed answers', async () => {
    const saved: Call[] = [];
    install((call) => {
      if (call.url.includes('/mileage/vehicle')) {
        if (call.method === 'PUT') saved.push(call);
        return json({
          year: 2026, placedInService: null, businessMiles: 2000, commutingMiles: 120, otherMiles: 200,
          totalMiles: 2320, personalUse: null, otherVehicle: null, evidence: null, writtenEvidence: null,
        });
      }
      return json(mapResult(EXCLUDED_ROWS));
    });
    render(<ScheduleCMapPanel query="taxYear=2026" rangeReady onError={() => {}} />);

    expect(await screen.findByText(/Part IV · Information on your vehicle/)).toBeTruthy();
    expect(screen.getByText(/Line 44b · Commuting miles from your log/).textContent).toContain('120.0');

    fireEvent.change(screen.getByLabelText(/Line 43/), { target: { value: '2026-01-15' } });
    fireEvent.click(within(screen.getByRole('group', { name: /Line 45/ })).getByLabelText('Yes'));
    fireEvent.click(screen.getByRole('button', { name: 'Save Part IV' }));

    await waitFor(() => expect(saved).toHaveLength(1));
    expect(saved[0]!.body).toMatchObject({ placedInService: '2026-01-15', personalUse: true, otherVehicle: null });
  });
});

it('shows the trip-log mileage as its own row under line 9 (BG-291)', async () => {
  const L9 = 'Schedule C line 9 — Car and truck expenses';
  installMap([
    ['', 'Mileage at the standard rate (from the trip log)', 'SCHC-9', L9, '', '1,450.00', 'Part II'],
    ['', 'Subtotal', 'SCHC-9', L9, '0.00', '1,450.00', 'Part II'],
  ]);
  render(<ScheduleCMapPanel query="taxYear=2026" rangeReady onError={() => {}} />);
  const row = (await screen.findByText('Mileage at the standard rate (from the trip log)')).closest('tr') as HTMLElement;
  expect(within(row).getByText('1,450.00')).toBeTruthy();
});
