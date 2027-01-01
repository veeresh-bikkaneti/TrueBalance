import { render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { Route } from '../../shared/route';
import { SortScreen } from './SortScreen';

// 2027-01-01T05:30Z is Dec 31 2026 11:30 PM in Chicago; 06:30Z is Jan 1 2027 12:30 AM.
// A UTC machine would print the UTC clock, so these assertions fail there.
vi.stubEnv('TZ', 'America/Chicago');

const routes: Route[] = [
  { path: '/vault', label: 'Lock them', order: 20, section: 'setup', icon: () => null, component: () => null },
];

const json = (body: unknown) =>
  new Response(JSON.stringify(body), { status: 200, headers: { 'Content-Type': 'application/json' } });

afterEach(() => {
  vi.unstubAllGlobals();
  window.sessionStorage.clear();
});

describe('SortScreen batch times', () => {
  it('runs in the pinned zone', () => {
    expect(new Date('2027-01-01T05:30:00Z').getHours()).toBe(23);
  });

  it('shows when each batch was added in this PC local time', async () => {
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      if (url === '/api/imports') {
        return json([
          { id: 'batch-late', extension: '.csv', status: 'staged', createdAtUtc: '2027-01-01T05:30:00Z', sourceName: 'late.csv' },
          { id: 'batch-early', extension: '.csv', status: 'staged', createdAtUtc: '2027-01-01T06:30:00Z', sourceName: 'early.csv' },
        ]);
      }
      return json([]);
    }));
    render(<SortScreen routes={routes} />);
    expect(await screen.findByText(/added Dec 31 2026, 11:30 PM/)).toBeTruthy();
    expect(await screen.findByText(/added Jan 1 2027, 12:30 AM/)).toBeTruthy();
  });
});
