import { fireEvent, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { ReportsScreen } from './ReportsScreen';

const json = (body: unknown) => new Response(JSON.stringify(body), { status: 200, headers: { 'Content-Type': 'application/json' } });
const month = (n: number) => String(n).padStart(2, '0');
const periods = Array.from({ length: 12 }, (_, i) => ({
  id: `p${i}`, name: `2026-${month(i + 1)}`, startDate: `2026-${month(i + 1)}-01`, endDate: `2026-${month(i + 1)}-28`,
  isLocked: true, lockedAtUtc: '2026-03-15T12:00:00Z',
}));

afterEach(() => vi.unstubAllGlobals());

describe('Close the year when the year is already locked (BG-163)', () => {
  it('turns the lock button off and says when the year was locked', async () => {
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      if (url.includes('/api/books/settings')) return json({ kinds: [], current: { kind: 'household', taxYear: 2026 } });
      if (url.includes('format=json')) return json({ report: { name: 'profit-and-loss', title: 'Profit and loss', periodLabel: 'Tax year 2026', columns: ['Name'], rows: [] }, warnings: [] });
      if (url.includes('/api/ledger/periods')) return json(periods);
      return json([]);
    }));

    render(<ReportsScreen />);
    await screen.findByText('No rows in this range.');
    fireEvent.click(screen.getByRole('tab', { name: 'Close the year' }));

    const button = await screen.findByRole('button', { name: '2026 is locked' });
    expect((button as HTMLButtonElement).disabled).toBe(true);
    expect(screen.getByText(/Locked on .*2026/)).toBeTruthy();
  });
});
