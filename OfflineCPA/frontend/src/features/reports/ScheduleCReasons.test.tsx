import { render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';

import { ScheduleCMapPanel } from './ScheduleCMapPanel';

/**
 * BG-180: no raw PII mask token ([ADDR fp:...]) in the Schedule C map's composed
 * text — reasons, warnings, statuses read as human words.
 * BG-194 (decision 12): the fixed-asset purchases row says the approved sentence
 * when none were found.
 */

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

afterEach(() => {
  vi.unstubAllGlobals();
});

function install(rows: string[][], warnings: string[] = []) {
  vi.stubGlobal(
    'fetch',
    vi.fn(async (url: string) => {
      if (String(url).includes('/api/reports/schedule-c-map')) {
        return json({
          report: {
            name: 'schedule-c-map',
            title: 'Schedule C map',
            periodLabel: 'Tax year 2026',
            columns: ['Account', 'Account name', 'Tax line', 'Line label', 'Recorded', 'Deductible', 'Section'],
            rows,
          },
          warnings,
        });
      }
      return json({ error: 'unexpected' }, 500);
    }),
  );
}

const FIXED_ASSET_LABEL = 'Equipment and other asset purchases - goes to depreciation, preparer to handle';
const NO_FIXED_ASSET_WORDING =
  'No fixed-asset purchases found (items expensed directly, like small equipment, stay on their expense line)';

/** Minimal map rows: a header, a status, and the rows each test adds. */
function baseRows(extra: string[][]): string[][] {
  return [
    ['', 'Business name', '', 'Fake Bakery LLC', '', '', 'Header'],
    ['', 'Tax year', '', '2026', '', '', 'Header'],
    ['', 'Lock status', '', 'The year is locked', '', '', 'Header'],
    ['', 'Ready for your CPA', '', '', '', '', 'Status'],
    ...extra,
  ];
}

function renderPanel() {
  render(<ScheduleCMapPanel query="year=2026" rangeReady={true} onError={() => undefined} />);
}

describe('BG-180 no raw mask tokens in Schedule C reasons', () => {
  it('renders mask tokens in composed text as human words, never as [ADDR fp:...]', async () => {
    install(
      baseRows([
        // A to-do reason whose account name carried a street address.
        [
          '5999',
          'Fake Misc [ADDR fp:abcdef0123456789] supplies',
          '',
          "See what's in Fake Misc [ADDR fp:abcdef0123456789] supplies, then pick a line",
          '240.00',
          '',
          'To do',
        ],
        // An excluded row whose reason text carried a token.
        ['', '', '', 'Paid to [PHONE fp:0123456789abcdef] - not on Schedule C', 'none found', '', 'Excluded on purpose'],
        // A worksheet note row.
        ['', '', 'SCHC-22', 'Note about [EMAIL fp:fedcba9876543210] receipts', '', '', 'Note'],
      ]),
      ['Cash basis: unpaid bills recorded for [ADDR fp:abcdef0123456789].'],
    );
    renderPanel();

    expect(await screen.findByText('Fake Bakery LLC')).toBeTruthy();

    // No raw token anywhere in the composed panel text.
    const shown = document.body.textContent ?? '';
    expect(shown).not.toMatch(/\[ADDR fp:/);
    expect(shown).not.toMatch(/\[PHONE fp:/);
    expect(shown).not.toMatch(/\[EMAIL fp:/);
    expect(shown).not.toMatch(/fp:[0-9a-f]{8,}/);

    // The words a person reads instead.
    expect(shown).toContain('an address');
    expect(shown).toContain('a phone number');
    expect(shown).toContain('an email address');
  });
});

describe('BG-194 fixed-asset wording (decision 12)', () => {
  it('says the approved sentence when no fixed-asset purchases were found', async () => {
    install(
      baseRows([
        ['', '', '', FIXED_ASSET_LABEL, 'none found', '', 'Excluded on purpose'],
        ['', '', '', 'Fixed assets sold or retired - preparer to handle', 'none found', '', 'Excluded on purpose'],
      ]),
    );
    renderPanel();

    expect(await screen.findByText(NO_FIXED_ASSET_WORDING)).toBeTruthy();
  });

  it('keeps the label and the amount when fixed-asset purchases exist', async () => {
    install(
      baseRows([['', '', '', FIXED_ASSET_LABEL, '3000.00', '', 'Excluded on purpose']]),
    );
    renderPanel();

    expect(await screen.findByText(FIXED_ASSET_LABEL)).toBeTruthy();
    expect(screen.getAllByText('3000.00').length).toBeGreaterThan(0);
    expect(screen.queryByText(NO_FIXED_ASSET_WORDING)).toBeNull();
  });
});
