import axe from 'axe-core';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';

import { CashFlowPanel } from './CashFlowPanel';

/**
 * TD-082 panel tests. Mirrors src/test-a11y.ts brokenRules: the feature import boundary
 * forbids reaching the src root from here. jsdom lays nothing out, so the colour
 * contrast rule has no pixels to measure and is off.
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
}

function install(handler: (call: Call) => Response) {
  const calls: Call[] = [];
  vi.stubGlobal(
    'fetch',
    vi.fn(async (url: string, init?: RequestInit) => {
      const call: Call = { url: String(url), method: init?.method ?? 'GET' };
      calls.push(call);
      return handler(call);
    }),
  );
  return calls;
}

/** A balanced book: the sections add up to 1600.00 and the cash accounts moved 1600.00. */
const TIED = {
  from: '2026-01-01',
  to: '2026-12-31',
  netIncome: 300,
  workingCapitalChange: 0,
  investingChange: -1000,
  financingChange: 2300,
  netChangeInCash: 1600,
  actualCashChange: 1600,
  tieOutDifference: 0,
  tiesOut: true,
  tieOutError: null,
  lines: [
    { code: '4000', name: 'Fake Sales', section: 'Operating', amount: 500 },
    { code: '5000', name: 'Fake Supplies', section: 'Operating', amount: -200 },
    { code: '1500', name: 'Fake Equipment', section: 'Investing', amount: -1000 },
    { code: '2100', name: 'Fake Loan', section: 'Financing', amount: 2000 },
    { code: '3300', name: 'Fake Owner Contributions', section: 'Financing', amount: 300 },
    { code: '1000', name: 'Fake Checking', section: 'Cash', amount: 1600 },
  ],
};

/** An unbalanced book: the sections add up to 0.00 but the cash accounts moved 100.00. */
const BROKEN = {
  ...TIED,
  netIncome: 0,
  workingCapitalChange: 0,
  investingChange: 0,
  financingChange: 0,
  netChangeInCash: 0,
  actualCashChange: 100,
  tieOutDifference: -100,
  tiesOut: false,
  tieOutError:
    'Tie-out failed: the sections add up to 0.00 but the cash accounts moved 100.00, a difference of -100.00.',
  lines: [{ code: '1000', name: 'Fake Checking', section: 'Cash', amount: 100 }],
};

const YEAR = new Date().getFullYear();

describe('CashFlowPanel', () => {
  it('renders every section and the summary figures, with a green tie-out check when it ties', async () => {
    const calls = install(() => json(TIED));
    render(<CashFlowPanel />);

    // The green check is a status, prominently above the figures.
    const status = await screen.findByRole('status');
    expect(status.textContent).toContain('Tie-out passed');
    expect(status.textContent).toContain('1600.00');

    // All five summary figures, plus the actual movement and the difference.
    expect(screen.getByText('Net income (income minus expenses)')).toBeTruthy();
    expect(screen.getByText('Working capital changes')).toBeTruthy();
    expect(screen.getByText('Investing (fixed assets)')).toBeTruthy();
    expect(screen.getByText('Financing (loans and equity)')).toBeTruthy();
    expect(screen.getByText('Net change in cash (sections add up to)')).toBeTruthy();
    expect(screen.getByText('Actual change in the cash accounts')).toBeTruthy();
    expect(screen.getByText('Tie-out difference')).toBeTruthy();
    expect(screen.getAllByText('300.00').length).toBeGreaterThan(0);
    expect(screen.getAllByText('1600.00').length).toBeGreaterThan(0);
    expect(screen.getAllByText('-1000.00').length).toBeGreaterThan(0);
    expect(screen.getAllByText('2300.00').length).toBeGreaterThan(0);

    // Every section renders in the detail table, even the one with no movement.
    expect(screen.getByText('Net income (operating accounts)')).toBeTruthy();
    expect(screen.getByText('Working capital changes (assets and liabilities, excluding cash)')).toBeTruthy();
    expect(screen.getByText('Investing (fixed asset accounts)')).toBeTruthy();
    expect(screen.getByText('Financing (loan and equity accounts)')).toBeTruthy();
    expect(screen.getByText('Cash accounts (actual movement)')).toBeTruthy();
    expect(screen.getByText('No movement in this range')).toBeTruthy();
    expect(screen.getByText('Fake Sales')).toBeTruthy();
    expect(screen.getByText('Fake Checking')).toBeTruthy();

    // The panel fetched the cash-flow route with its own date range.
    expect(calls.length).toBe(1);
    expect(calls[0].url).toContain('/reports/cash-flow?');
    expect(calls[0].url).toContain(`from=${YEAR}-01-01`);
    expect(calls[0].url).toContain(`to=${YEAR}-12-31`);
  });

  it('shows a red warning with the server error text when the tie-out fails', async () => {
    install(() => json(BROKEN));
    render(<CashFlowPanel />);

    const alert = await screen.findByRole('alert');
    expect(alert.textContent).toContain('Tie-out failed');
    expect(alert.textContent).toContain('the sections add up to 0.00 but the cash accounts moved 100.00');
    // The mismatch is never hidden: the difference row shows -100.00 too.
    expect(screen.getByText('Tie-out difference')).toBeTruthy();
    expect(screen.getAllByText('-100.00').length).toBeGreaterThan(0);
    expect(screen.queryByRole('status')).toBeNull();
  });

  it('refetches when the from/to dates change', async () => {
    const calls = install(() => json(TIED));
    render(<CashFlowPanel />);
    await screen.findByRole('status');

    fireEvent.change(screen.getByLabelText('From'), { target: { value: '2026-03-01' } });
    fireEvent.change(screen.getByLabelText('To'), { target: { value: '2026-03-31' } });

    await waitFor(() => {
      expect(calls.some((call) => call.url.includes('from=2026-03-01') && call.url.includes('to=2026-03-31'))).toBe(
        true,
      );
    });
  });

  it('does not fetch the invalid range and says why', async () => {
    const calls = install(() => json(TIED));
    render(<CashFlowPanel />);
    await screen.findByRole('status');

    fireEvent.change(screen.getByLabelText('From'), { target: { value: '2026-12-31' } });
    fireEvent.change(screen.getByLabelText('To'), { target: { value: '2026-01-01' } });

    expect(await screen.findByText(/the end date must be on or after the start date/i)).toBeTruthy();
    // No request ever carried the invalid combination (an intermediate valid state may fetch).
    expect(
      calls.some((call) => call.url.includes('from=2026-12-31') && call.url.includes('to=2026-01-01')),
    ).toBe(false);
  });

  it('shows the API error inline and reports it through onError', async () => {
    install(() => json({ error: 'The range is locked.' }, 400));
    const onError = vi.fn();
    render(<CashFlowPanel onError={onError} />);

    const alert = await screen.findByRole('alert');
    expect(alert.textContent).toContain('The range is locked.');
    expect(onError).toHaveBeenCalledWith('The range is locked.');
  });

  it('shows an empty state when the range has no posted lines', async () => {
    install(() => json({ ...TIED, lines: [] }));
    render(<CashFlowPanel />);

    expect(await screen.findByText('No posted ledger lines in this range.')).toBeTruthy();
    // The summary and the green tie-out still render: 0.00 ties with 0.00.
    expect(screen.getByRole('status').textContent).toContain('Tie-out passed');
  });

  it('has no broken a11y rules', async () => {
    install(() => json(TIED));
    const { container } = render(<CashFlowPanel />);
    await screen.findByRole('status');
    expect(await brokenRules(container)).toEqual([]);
  });
});
