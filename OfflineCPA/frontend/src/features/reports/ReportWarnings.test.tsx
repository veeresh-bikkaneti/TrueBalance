import { fireEvent, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';

import { ReportsScreen } from './ReportsScreen';

/**
 * BG-175 (decision 9): the cash-basis warning comes from one place — the report
 * response's warnings — and shows on all five report views: profit and loss,
 * balance sheet, trial balance, general ledger and the Schedule C map.
 */

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

afterEach(() => {
  vi.unstubAllGlobals();
});

const CASH_WARNING =
  'Cash basis: you have unpaid bills or money customers still owe recorded (Accounts Payable / Accounts Receivable). These numbers include them; on cash basis they count only when paid. Your preparer can adjust.';

const KINDS = ['profit-and-loss', 'balance-sheet', 'trial-balance', 'general-ledger', 'schedule-c-map'];
const KIND_BUTTONS: Record<string, string> = {
  'profit-and-loss': 'Profit and loss',
  'balance-sheet': 'Balance sheet',
  'trial-balance': 'Trial balance',
  'general-ledger': 'General ledger',
  'schedule-c-map': 'Schedule C map',
};

function install() {
  vi.stubGlobal(
    'fetch',
    vi.fn(async (url: string) => {
      const target = String(url);
      if (target.includes('/api/books/settings')) {
        return json({ kinds: [], current: { kind: 'sole-proprietor', taxYear: 2026 } });
      }
      const kind = KINDS.find((k) => target.includes(`/api/reports/${k}`));
      if (kind && target.includes('format=json')) {
        return json({
          report: {
            name: kind,
            title: kind,
            periodLabel: 'Tax year 2026, cash basis',
            columns: ['Name', 'Amount'],
            rows: [],
          },
          warnings: [CASH_WARNING],
        });
      }
      return json({ error: 'unexpected' }, 500);
    }),
  );
}

describe('BG-175 cash-basis warning on all five report views', () => {
  it('shows the warning from the response on each of the five report views', async () => {
    install();
    render(<ReportsScreen />);

    // The first view loads on its own.
    expect(await screen.findByText(CASH_WARNING)).toBeTruthy();

    for (const kind of KINDS.slice(1)) {
      fireEvent.click(screen.getByRole('button', { name: KIND_BUTTONS[kind] }));
      expect(await screen.findByText(CASH_WARNING), `warning missing on ${kind}`).toBeTruthy();
    }
  });
});
