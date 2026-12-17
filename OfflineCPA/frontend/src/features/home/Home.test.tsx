import { fireEvent, render, screen } from '@testing-library/react';

import { afterEach, describe, expect, it, vi } from 'vitest';

import type { Route } from '../../shared/route';

import { countWaiting } from './counts';
import { Home } from './Home';

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

const routes: Route[] = [];

afterEach(() => {
  vi.unstubAllGlobals();
});

describe('Home', () => {
  it('shows the reminder banner only when the reminder is due, and Remind me tomorrow snoozes it', async () => {
    let due = true;
    vi.stubGlobal(
      'fetch',
      vi.fn(async (url: string) => {
        if (String(url).startsWith('/api/backups/remind-tomorrow')) {
          due = false;
          return json({ remindAfterUtc: '2026-12-05T10:00:00Z' });
        }
        if (String(url).startsWith('/api/backups/status')) {
          return json({
            folder: 'D:\\Backups', lastBackupAtUtc: '2026-11-01T08:00:00Z', reminderDays: 14,
            remindAfterUtc: null, daysSinceBackup: 18, reminderDue: due, lockedPeriodPending: null,
            sameVolumeAsBooks: false, tipDismissed: false, passphraseChangedSinceBackup: false,
          });
        }
        return json({ error: 'unexpected' }, 500);
      }),
    );

    render(<Home routes={routes} />);

    expect(await screen.findByText(/No backup for 18 days/)).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: 'Remind me tomorrow' }));
    expect(await screen.findByText(/Go to/)).toBeTruthy();
    expect(screen.queryByText(/No backup for/)).toBeNull();
  });

  it('hides the banner while the setting is Never or not yet due', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (url: string) => {
        if (String(url).startsWith('/api/backups/status')) {
          return json({
            folder: 'D:\\Backups', lastBackupAtUtc: '2026-12-03T08:00:00Z', reminderDays: 0,
            remindAfterUtc: null, daysSinceBackup: 40, reminderDue: false, lockedPeriodPending: null,
            sameVolumeAsBooks: false, tipDismissed: false, passphraseChangedSinceBackup: false,
          });
        }
        return json({ error: 'unexpected' }, 500);
      }),
    );

    render(<Home routes={routes} />);
    await screen.findByText(/Go to/);
    expect(screen.queryByText(/No backup for/)).toBeNull();
  });

  it('names a locked period until a backup is made', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (url: string) => {
        if (String(url).startsWith('/api/backups/status')) {
          return json({
            folder: 'D:\\Backups', lastBackupAtUtc: '2026-12-01T08:00:00Z', reminderDays: 14,
            remindAfterUtc: null, daysSinceBackup: 1, reminderDue: false, lockedPeriodPending: 'Fake Period 2026',
            sameVolumeAsBooks: false, tipDismissed: false, passphraseChangedSinceBackup: false,
          });
        }
        return json({ error: 'unexpected' }, 500);
      }),
    );

    render(<Home routes={routes} />);
    expect(await screen.findByText(/You locked Fake Period 2026/)).toBeTruthy();
  });
});

describe('Home, what needs you', () => {
  const answers: Record<string, unknown> = {
    '/api/imports': [{ id: 'b1', extension: '.csv', status: 'Staged' }],
    '/api/imports/b1/rows': [{ row: { id: 'r1', status: 'Pending' } }, { row: { id: 'r2', status: 'Posted' } }],
    '/api/expenses': [{ id: 'e1', status: 'NeedsPaidWith', categoryAccountId: null }],
    '/api/papers': [{ id: 'p1', status: 'Ready' }],
    '/api/ledger/opening-balances': { lines: [] },
  };
  const all = ['/ledger', '/expenses', '/mileage', '/vendors', '/reports', '/settings', '/privacy'].map(
    (path) => ({ path, label: path.slice(1) }) as Route,
  );

  it('counts what is waiting and keeps the first-run list until it is done', async () => {
    vi.stubGlobal('fetch', vi.fn(async (url: string) => (url in answers ? json(answers[url]) : json({ error: 'no' }, 500))));
    render(<Home routes={all} />);
    expect(await screen.findByText('statement lines waiting to be posted')).toBeTruthy();
    expect(screen.getByText('Start here: 4 steps')).toBeTruthy();
    expect(screen.getByRole('link', { name: 'Opening balances' })).toBeTruthy();
    expect(screen.queryByText('papers waiting for you to check')).toBeNull();
  });

  it('says it could not count, and still lists all six screens', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => json({ error: 'no' }, 500)));
    render(<Home routes={all} />);
    expect(await screen.findByText(/Could not count what is waiting/)).toBeTruthy();
    const links = screen.getByRole('navigation', { name: 'Go to' }).querySelectorAll('a');
    expect([...links].map((a) => a.getAttribute('href'))).toEqual(
      ['#/ledger', '#/expenses', '#/mileage', '#/vendors', '#/reports', '#/settings'],
    );
  });
});

describe('countWaiting matches what Sort and post and Expenses still ask for', () => {
  const answers: Record<string, unknown> = {
    '/api/imports': [{ id: 'b1', extension: '.csv', status: 'Staged' }],
    '/api/imports/b1/rows': [
      { row: { id: 'r1', status: 'Pending' } },
      // The other side of a transfer: booked already, but it still waits for the Match click.
      { row: { id: 'r2', status: 'Pending' }, bookedEntryId: 'entry-1' },
      { row: { id: 'r3', status: 'Posted' } },
    ],
    '/api/expenses': [
      { id: 'e1', status: 'ReadyToPost', categoryAccountId: 'c1', creditAccountId: null },
      { id: 'e2', status: 'ReadyToPost', categoryAccountId: 'c1', creditAccountId: 'a1' },
      { id: 'e3', status: 'Posted', categoryAccountId: 'c1', creditAccountId: 'a1' },
    ],
    '/api/papers': [],
    '/api/ledger/opening-balances': { lines: [] },
  };

  it('counts a line whose other side is booked, and a ready expense with no account to come out of', async () => {
    vi.stubGlobal('fetch', vi.fn(async (url: string) => (url in answers ? json(answers[url]) : json({ error: 'no' }, 500))));
    const waiting = await countWaiting();
    expect(waiting.lines).toBe(2);
    expect(waiting.expenses).toBe(1);
  });
});
