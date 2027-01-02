import { render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { TemplatesScreen } from './TemplatesScreen';

// 2027-01-01T05:30Z is Dec 31 2026 11:30 PM in Chicago; 06:30Z is Jan 1 2027 12:30 AM.
vi.stubEnv('TZ', 'America/Chicago');

const json = (body: unknown) =>
  new Response(JSON.stringify(body), { status: 200, headers: { 'Content-Type': 'application/json' } });

afterEach(() => {
  vi.unstubAllGlobals();
});

describe('TemplatesScreen last-used time', () => {
  it('shows last used in this PC local time, not UTC', async () => {
    vi.stubGlobal('fetch', vi.fn(async () =>
      json([{ id: 't1', name: 'My bank', kindId: 'statement', format: 'csv', timesUsed: 3, lastUsedUtc: '2027-01-01T05:30:00Z', layoutConfirmed: true }]),
    ));
    render(<TemplatesScreen />);
    expect(await screen.findByText(/last Dec 31 2026, 11:30 PM/)).toBeTruthy();
  });
});
