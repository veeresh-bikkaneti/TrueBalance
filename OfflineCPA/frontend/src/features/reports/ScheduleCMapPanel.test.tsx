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

/** Fake rows shaped exactly like the backend contract; every name is "Fake ...". */
function mapRows(options: { readiness?: string; lockValue?: string; difference?: string; causes?: string[][] } = {}): string[][] {
  const readiness = options.readiness ?? 'Not ready for your CPA';
  const rows: string[][] = [
    ['', 'Business name', '', 'Fake Bakery LLC', '', '', 'Header'],
    ['', 'Tax year', '', '2026', '', '', 'Header'],
    ['', 'Basis', '', 'Cash', '', '', 'Header'],
    ['', 'Lock status', '', options.lockValue ?? NOT_LOCKED, '', '', 'Header'],
    ['', readiness, '', '', '', '', 'Status'],
  ];
  if (readiness !== 'Ready for your CPA') {
    rows.push(['5999', 'Fake Miscellaneous', '', 'Not on a tax line - assign a line', '240.00', '', 'To do']);
  }
  rows.push(
    ['3000', 'Fake Owner equity', '', 'Owner draws and contributions - not on Schedule C', '2000.00', '', 'Excluded on purpose'],
    ['1500', 'Fake Fixed assets', '', 'Equipment and other asset purchases - goes to depreciation, preparer to handle', '3000.00', '', 'Excluded on purpose'],
    ['', 'Transfers between your own accounts are not income or expense.', '', '', '', '', 'Excluded on purpose'],
    ['4000', 'Fake Sales', 'SCHC-1', 'Line 1: Gross receipts or sales', '48000.00', '48000.00', 'Part I'],
    ['', 'Subtotal', 'SCHC-1', 'Line 1: Gross receipts or sales', '48000.00', '48000.00', 'Part I'],
    ['', '', 'SCHC-2', 'Line 2: Returns and allowances (sales returns)', '', '', 'Part I'],
    ['', '', 'SCHC-7', 'Line 7: Gross income (line 1 minus line 2 minus line 4)', '48000.00', '48000.00', 'Part I'],
    ['5800', 'Fake Flour and baking supplies', 'SCHC-22', 'Line 22: Supplies', '1500.00', '1500.00', 'Part II'],
    ['', 'Subtotal', 'SCHC-22', 'Line 22: Supplies', '1500.00', '1500.00', 'Part II'],
    ['', 'Book depreciation from your books; your preparer figures tax depreciation on Form 4562.', '', '', '', '', 'Note'],
    ['', '', 'SCHC-28', 'Line 28: Total expenses (lines 8 through 27b)', '1620.00', '1620.00', 'Part II'],
    ['', '', 'SCHC-29', 'Line 29: Tentative profit or (loss) (line 7 minus line 28)', '46380.00', '46380.00', 'Part II'],
    ['', 'Line 30 (home office) and line 31 are completed on the return by your preparer.', '', '', '', '', 'Note'],
    ['6200', 'Fake Bank charges', 'SCHC-27B', 'Line 27b: Other expenses', '120.00', '120.00', 'Part V'],
    ['', 'Part V total - feeds line 27b', 'SCHC-27B', '', '120.00', '120.00', 'Part V'],
    ['', '', '', 'Books P&L net income for the same period (all income and expense accounts, recorded at 100%)', '46140.00', '', 'Tie-out'],
    ['', '', '', 'Add back meals recorded but not deductible (50% share, IRS Pub 463)', '0.00', '', 'Tie-out'],
    ['', '', '', 'Add back items not on a Schedule C line yet (unmapped accounts)', '240.00', '', 'Tie-out'],
    ['', '', '', 'Line 29 per this tie-out', '46380.00', '', 'Tie-out'],
    ['', '', '', 'Line 29 on the report above (form path)', '46380.00', '', 'Tie-out'],
    ['', '', '', 'Difference', options.difference ?? '0.00', '', 'Tie-out'],
    ...(options.causes ?? []),
    ['', 'Meals are recorded at 100%; the deductible column shows the 50% share (IRS Pub 463, Schedule C line 24b); preparer to confirm.', '', '', '', '', 'Note'],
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
      return new Response(new Blob(['a,b']), { status: 200, headers: { 'Content-Type': 'text/csv' } });
    }
    return json({ error: 'nope' }, 400);
  });
}

function renderPanel(query = 'year=2026') {
  return render(<ScheduleCMapPanel query={query} rangeReady={true} onError={() => {}} />);
}

describe('ScheduleCMapPanel', () => {
  it('renders the sections from the API rows', async () => {
    installMap(mapRows());
    renderPanel();
    expect(await screen.findByText('Fake Bakery LLC')).toBeTruthy();

    // Heading, lede and the readiness pill.
    expect(screen.getByRole('heading', { name: 'Reports · Schedule C map' })).toBeTruthy();
    const readinessPill = screen.getAllByText('Not ready for your CPA').find((el) => el.className.includes('scm-pill'));
    expect(readinessPill?.className).toContain('warn');

    // The lock warning banner carries the exact not-locked sentence.
    expect(screen.getByRole('status').textContent).toContain(NOT_LOCKED);

    // Header facts, all from the API rows (the basis shows as a pill and as a fact).
    expect(screen.getAllByText('Cash').length).toBe(2);
    expect(screen.getByText('Lock status')).toBeTruthy();

    // Stat strip: line 29 from the SCHC-29 row, the to-do and left-out totals summed.
    expect(screen.getByText('Line 29 · tentative profit')).toBeTruthy();
    expect(screen.getByText('Not on a tax line yet (1 account)')).toBeTruthy();
    expect(screen.getByText('Left out on purpose (2 items)')).toBeTruthy();
    expect(screen.getAllByText('46380.00').length).toBeGreaterThan(0);
    expect(screen.getAllByText('5000.00').length).toBeGreaterThan(0);

    // To do panel: the unmapped account with its Assign a line button.
    const todoRow = screen.getByText('Fake Miscellaneous').closest('tr') as HTMLElement;
    expect(within(todoRow).getByText('240.00')).toBeTruthy();
    expect(within(todoRow).getByRole('button', { name: /Assign a line/ })).toBeTruthy();

    // Excluded-on-purpose panel with amounts and the transfers note.
    const excludedRow = screen.getByText('Fake Owner equity').closest('tr') as HTMLElement;
    expect(within(excludedRow).getByText('2000.00')).toBeTruthy();
    expect(screen.getByText('Transfers between your own accounts are not income or expense.')).toBeTruthy();

    // Worksheet: section headers, line label rows, indented account rows, bold subtotals,
    // dimmed empty lines, highlighted computed rows and small notes.
    expect(screen.getByText('Part I').closest('tr')?.className).toContain('scm-sec');
    expect(screen.getByText('Part V').closest('tr')?.className).toContain('scm-sec');
    const lineTrigger = screen.getByRole('button', { name: 'Line 22: Supplies' });
    expect(lineTrigger.closest('tr')?.className).toContain('scm-ln');
    const accountTrigger = screen.getByRole('button', { name: 'Fake Flour and baking supplies' });
    expect(accountTrigger.closest('td')?.className).toContain('scm-ind');
    expect(screen.getByText('Line 22: Supplies · Subtotal').closest('tr')?.className).toContain('scm-sub');
    expect(screen.getByText('Line 2: Returns and allowances (sales returns)').closest('tr')?.className).toContain('scm-empty');
    expect(screen.getByText(/Line 29: Tentative profit/).closest('tr')?.className).toContain('scm-calc');
    expect(screen.getByText('Part V total - feeds line 27b').closest('tr')?.className).toContain('scm-total');
    expect(screen.getByText(/Book depreciation from your books/).closest('tr')?.className).toContain('scm-note');

    // Tie-out steps with Difference 0.00 styled ok.
    expect(screen.getByText(/Books P&L net income for the same period/)).toBeTruthy();
    expect(screen.getByText('Difference').closest('tr')?.className).toContain('scm-ok');
    expect(screen.getByText('Difference 0.00').className).toContain('ok');

    // Action bar with the exact primary label and the persistent note.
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
    fireEvent.click(screen.getByRole('button', { name: 'Line 22: Supplies' }));
    await screen.findAllByText('Fake masked memo');
    expect(await brokenRules(container)).toEqual([]);
  });

  it('opens the drill-down with Enter and closes it with Escape, returning focus to the trigger', async () => {
    const calls: Call[] = [];
    installMap(mapRows(), calls);
    renderPanel();
    await screen.findByText('Fake Bakery LLC');

    const trigger = screen.getByRole('button', { name: 'Line 22: Supplies' });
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

    fireEvent.click(screen.getByRole('button', { name: 'Line 22: Supplies' }));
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

  it('downloads the CSV through the save path', async () => {
    const createObjectURL = vi.fn(() => 'blob:fake');
    Object.assign(URL, { createObjectURL, revokeObjectURL: vi.fn() });
    const anchorClick = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {});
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
    expect(createObjectURL).toHaveBeenCalled();
    expect(anchorClick).toHaveBeenCalled();
    expect(await screen.findByText(/schedule-c-map\.csv saved/)).toBeTruthy();
  });

  it('renders the not-ready and non-zero-difference states with warn and bad styling plus the causing accounts', async () => {
    installMap(
      mapRows({
        difference: '240.00',
        causes: [['5999', 'Fake Miscellaneous', 'SCHC-NONE', '', '240.00', '', 'Tie-out']],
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

  it('shows the ready pill and no lock banner when the year is locked and every account is mapped', async () => {
    installMap(mapRows({ readiness: 'Ready for your CPA', lockValue: 'The year is locked' }));
    renderPanel();
    await screen.findByText('Fake Bakery LLC');

    const readyPill = screen.getAllByText('Ready for your CPA').find((el) => el.className.includes('scm-pill'));
    expect(readyPill?.className).toContain('ok');
    expect(screen.queryByRole('status')).toBeNull();
    expect(screen.getByText('Every account with activity is on a tax line.')).toBeTruthy();
  });

  it('sends Assign a line to the ledger route hash', async () => {
    installMap(mapRows());
    renderPanel();
    await screen.findByText('Fake Bakery LLC');

    fireEvent.click(screen.getByRole('button', { name: /Assign a line/ }));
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
