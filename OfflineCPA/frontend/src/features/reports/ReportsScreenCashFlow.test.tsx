import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';

import { ReportsScreen } from './ReportsScreen';

/**
 * BG-246: the Cash flow report crashed the whole Reports screen. The generic report
 * effect fetched /reports/cash-flow?year=…&format=json, the dedicated endpoint answered
 * 200 with the CashFlowResult shape (not the generic ReportResult shape), the effect
 * stored it as `report`, and the next render read report.report.rows off undefined —
 * "Cannot read properties of undefined (reading 'rows')" — so the error boundary took
 * the screen down. These tests drive the screen with the server's real answers, the
 * real request shapes and the real error body, and require: the panel's own request
 * succeeds and renders, a refusal shows the server's plain sentence, and no answer
 * shape ever throws.
 */

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

afterEach(() => {
  vi.unstubAllGlobals();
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

const settings = () => json({ kinds: [], current: { kind: 'sole-proprietor', taxYear: 2026 } });

/** The generic report answer (ReportResult shape) the other report buttons render. */
const emptyReport = () =>
  json({
    report: {
      name: 'profit-and-loss',
      title: 'Profit and loss',
      periodLabel: 'Tax year 2026 (recordkeeping support only; not tax or legal advice)',
      columns: ['Name', 'Amount'],
      rows: [],
    },
    warnings: [],
  });

const YEAR = new Date().getFullYear();

/** The dedicated endpoint's real answer, captured from the running server on fresh books. */
const cashFlowResult = () =>
  json({
    from: `${YEAR}-01-01`,
    to: `${YEAR}-12-31`,
    netIncome: 0,
    workingCapitalChange: 0,
    investingChange: 0,
    financingChange: 0,
    netChangeInCash: 0,
    actualCashChange: 0,
    tieOutDifference: 0,
    tiesOut: true,
    tieOutError: null,
    lines: [],
  });

/** The panel's own request, exactly as CashFlowPanel builds it. */
const panelUrl = `/api/reports/cash-flow?from=${YEAR}-01-01&to=${YEAR}-12-31`;

describe('ReportsScreen cash flow (BG-246)', () => {
  it('renders the cash flow panel from the server real answers and never fetches it through the generic report path', async () => {
    const calls = install((call) => {
      if (call.url.includes('/api/books/settings')) return settings();
      if (call.url === panelUrl) return cashFlowResult();
      if (call.url.includes('/api/reports/cash-flow')) return cashFlowResult();
      if (call.url.includes('format=json')) return emptyReport();
      return json({ error: 'nope' }, 400);
    });

    render(<ReportsScreen />);
    await screen.findByText('No rows in this range.');

    fireEvent.click(screen.getByRole('button', { name: 'Cash flow' }));

    // The panel renders the server's tie-out sentence.
    const status = await screen.findByRole('status');
    expect(status.textContent).toContain('Tie-out passed');
    // The generic report effect never fetches cash-flow: only the panel's own request fires.
    const cashFlowCalls = calls.filter((call) => call.url.includes('/api/reports/cash-flow'));
    expect(cashFlowCalls.map((call) => call.url)).toEqual([panelUrl]);
    // The screen itself is still standing.
    expect(screen.getByRole('tab', { name: 'Reports' })).toBeTruthy();
  });

  it('shows the server plain sentence when the cash flow request is refused, and never throws', async () => {
    install((call) => {
      if (call.url.includes('/api/books/settings')) return settings();
      if (call.url === panelUrl) {
        return json({ error: 'That number is outside the allowed range.' }, 400);
      }
      // Pre-fix the generic effect also fetched cash-flow; answer it the way the server
      // really answers that URL (200, CashFlowResult shape) so the old poisoning crash
      // is what this test catches.
      if (call.url.includes('/api/reports/cash-flow')) return cashFlowResult();
      if (call.url.includes('format=json')) return emptyReport();
      return json({ error: 'nope' }, 400);
    });

    render(<ReportsScreen />);
    await screen.findByText('No rows in this range.');

    fireEvent.click(screen.getByRole('button', { name: 'Cash flow' }));

    const alerts = await screen.findAllByRole('alert');
    expect(alerts.some((alert) => alert.textContent?.includes('That number is outside the allowed range.'))).toBe(true);
    expect(screen.getByRole('tab', { name: 'Reports' })).toBeTruthy();
    expect(screen.queryByText('This screen could not load.')).toBeNull();
  });

  it('shows a plain sentence when the cash flow answer carries the wrong shape, and never throws', async () => {
    install((call) => {
      if (call.url.includes('/api/books/settings')) return settings();
      if (call.url === panelUrl) return emptyReport(); // wrong shape on purpose
      if (call.url.includes('/api/reports/cash-flow')) return json({ error: 'nope' }, 400);
      if (call.url.includes('format=json')) return emptyReport();
      return json({ error: 'nope' }, 400);
    });

    render(<ReportsScreen />);
    await screen.findByText('No rows in this range.');

    fireEvent.click(screen.getByRole('button', { name: 'Cash flow' }));

    await waitFor(() => {
      expect(screen.queryByText('This screen could not load.')).toBeNull();
    });
    const alerts = await screen.findAllByRole('alert');
    expect(
      alerts.some((alert) => alert.textContent?.includes('The report could not be built. Nothing was saved. Try again.')),
    ).toBe(true);
    expect(screen.getByRole('tab', { name: 'Reports' })).toBeTruthy();
  });

  it('shows a plain sentence when a cash flow line is malformed, and never throws', async () => {
    install((call) => {
      if (call.url.includes('/api/books/settings')) return settings();
      if (call.url === panelUrl) {
        return json({
          from: `${YEAR}-01-01`,
          to: `${YEAR}-12-31`,
          netIncome: 0,
          workingCapitalChange: 0,
          investingChange: 0,
          financingChange: 0,
          netChangeInCash: 0,
          actualCashChange: 0,
          tieOutDifference: 0,
          tiesOut: true,
          tieOutError: null,
          lines: [{ code: '1000', name: 'Fake Checking', section: 'Cash' }], // no amount
        });
      }
      if (call.url.includes('/api/reports/cash-flow')) return json({ error: 'nope' }, 400);
      if (call.url.includes('format=json')) return emptyReport();
      return json({ error: 'nope' }, 400);
    });

    render(<ReportsScreen />);
    await screen.findByText('No rows in this range.');

    fireEvent.click(screen.getByRole('button', { name: 'Cash flow' }));

    const alerts = await screen.findAllByRole('alert');
    expect(
      alerts.some((alert) => alert.textContent?.includes('The report could not be built. Nothing was saved. Try again.')),
    ).toBe(true);
    expect(screen.queryByText('This screen could not load.')).toBeNull();
    expect(screen.getByRole('tab', { name: 'Reports' })).toBeTruthy();
  });
});
