import { fireEvent, render, screen, waitFor } from '@testing-library/react';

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
  it('does not tick book setup when the books have no accounts, and links to setup (BG-269)', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (url: string) => {
        if (String(url) === '/api/books/settings') return json({ kinds: [], current: { accountCount: 0, taxYear: 2026 } });
        if (String(url) === '/api/ledger/opening-balances') return json({ lines: [] });
        if (String(url).startsWith('/api/backups/status')) return json({ error: 'unexpected' }, 500);
        return json([]);
      }),
    );
    render(<Home routes={routes} />);
    const link = await screen.findByRole('link', { name: 'Set up books' });
    expect(link.getAttribute('href')).toBe('#/setup');
    expect(screen.getByLabelText('Step 1')).toBeTruthy();
  });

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

  it('refreshes the lock banner when the window regains focus or the hash changes, without a reload (BG-140)', async () => {
    let locked: string | null = 'February 2026';
    vi.stubGlobal(
      'fetch',
      vi.fn(async (url: string) => {
        if (String(url).startsWith('/api/backups/status')) {
          return json({
            folder: 'D:\\Backups', lastBackupAtUtc: '2026-12-01T08:00:00Z', reminderDays: 14,
            remindAfterUtc: null, daysSinceBackup: 1, reminderDue: false, lockedPeriodPending: locked,
            sameVolumeAsBooks: false, tipDismissed: false, passphraseChangedSinceBackup: false,
          });
        }
        return json({ error: 'unexpected' }, 500);
      }),
    );

    render(<Home routes={routes} />);

    // The first read answers with a pending lock, so the banner names it.
    expect(await screen.findByText(/You locked February 2026/)).toBeTruthy();

    // The period is reopened on another screen (Reports > Close the year); the next read answers null.
    locked = null;
    fireEvent.focus(window);
    await waitFor(() => expect(screen.queryByText(/You locked/)).toBeNull());

    // A new lock elsewhere shows on the next hash change, still without a page reload.
    locked = 'March 2026';
    fireEvent(window, new Event('hashchange'));
    expect(await screen.findByText(/You locked March 2026/)).toBeTruthy();
  });
});

describe('Home, what needs you', () => {
  const answers: Record<string, unknown> = {
    '/api/imports': [{ id: 'b1', extension: '.csv', status: 'staged' }],
    '/api/imports/b1/rows': [{ row: { id: 'r1', status: 'pending' } }, { row: { id: 'r2', status: 'posted' } }],
    '/api/expenses': [{ id: 'e1', status: 'needsPaidWith', categoryAccountId: null }],
    '/api/papers': [{ id: 'p1', status: 'Ready', ready: 'done' }],
    '/api/ledger/opening-balances': { lines: [] },
    '/api/books/settings': { current: { accountCount: 3 } },
  };
  const all = ['/ledger', '/expenses', '/mileage', '/vendors', '/reports', '/settings', '/privacy'].map(
    (path) => ({ path, label: path.slice(1) }) as Route,
  );

  it('counts what is waiting and keeps the first-run list until it is done', async () => {
    vi.stubGlobal('fetch', vi.fn(async (url: string) => (url in answers ? json(answers[url]) : json({ error: 'no' }, 500))));
    render(<Home routes={all} />);
    expect(await screen.findByText('statement line waiting to be posted')).toBeTruthy();
    expect(screen.getByText('Start here: 4 steps')).toBeTruthy();
    expect(screen.getByRole('link', { name: 'Opening balances' })).toBeTruthy();
    expect(screen.queryByText('papers waiting for you to check')).toBeNull();
  });

  // BG-173: one inbox rule (the backend InboxRule.IsUnimported) drives the Home
  // count, so a paper that is not 'Needs you' but still unimported keeps Home from
  // saying "All caught up".
  it('does not say All caught up while an unimported paper sits in the inbox', async () => {
    const quiet: Record<string, unknown> = {
      '/api/imports': [],
      '/api/expenses': [],
      '/api/papers': [{ id: 'p1', status: "Can't read", ready: 'failed' }],
      '/api/ledger/opening-balances': { lines: [{}] },
      '/api/books/settings': { current: { accountCount: 3 } },
    };
    vi.stubGlobal('fetch', vi.fn(async (url: string) => (url in quiet ? json(quiet[url]) : json({ error: 'no' }, 500))));
    render(<Home routes={all} />);

    expect(await screen.findByText('paper waiting for you to check')).toBeTruthy();
    expect(screen.queryByText(/All caught up/)).toBeNull();
  });

  // BG-201: one paper is "1 paper waiting for you to check", not "1 papers".
  it('reads one waiting paper and one waiting line in the singular', async () => {
    const one: Record<string, unknown> = {
      '/api/imports': [{ id: 'b1', status: 'staged' }],
      '/api/imports/b1/rows': [
        { row: { status: 'pending' }, bookedEntryId: null },
      ],
      '/api/expenses': [],
      '/api/papers': [{ id: 'p1', status: 'Needs you', ready: 'needsYou' }],
      '/api/ledger/opening-balances': { lines: [{}] },
      '/api/books/settings': { current: { accountCount: 3 } },
    };
    vi.stubGlobal('fetch', vi.fn(async (url: string) => (url in one ? json(one[url]) : json({ error: 'no' }, 500))));
    render(<Home routes={all} />);

    const papers = (await screen.findByText('paper waiting for you to check')).closest('li') as HTMLElement;
    expect(papers.querySelector('.home-count')?.textContent).toBe('1');
    const lines = screen.getByText('statement line waiting to be posted').closest('li') as HTMLElement;
    expect(lines.querySelector('.home-count')?.textContent).toBe('1');
    expect(screen.queryByText('papers waiting for you to check')).toBeNull();
    expect(screen.queryByText('statement lines waiting to be posted')).toBeNull();
  });

  it('says All caught up when every paper is imported per the one inbox rule', async () => {
    const quiet: Record<string, unknown> = {
      '/api/imports': [],
      '/api/expenses': [],
      '/api/papers': [{ id: 'p1', status: 'Ready', ready: 'done' }],
      '/api/ledger/opening-balances': { lines: [{}] },
      '/api/books/settings': { current: { accountCount: 3 } },
    };
    vi.stubGlobal('fetch', vi.fn(async (url: string) => (url in quiet ? json(quiet[url]) : json({ error: 'no' }, 500))));
    render(<Home routes={all} />);

    expect(await screen.findByText(/All caught up/)).toBeTruthy();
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
    '/api/imports': [{ id: 'b1', extension: '.csv', status: 'staged' }],
    '/api/imports/b1/rows': [
      { row: { id: 'r1', status: 'pending' } },
      // The other side of a transfer: booked already, but it still waits for the Match click.
      { row: { id: 'r2', status: 'pending' }, bookedEntryId: 'entry-1' },
      { row: { id: 'r3', status: 'posted' } },
    ],
    '/api/expenses': [
      { id: 'e1', status: 'readyToPost', categoryAccountId: 'c1', creditAccountId: null },
      { id: 'e2', status: 'readyToPost', categoryAccountId: 'c1', creditAccountId: 'a1' },
      { id: 'e3', status: 'posted', categoryAccountId: 'c1', creditAccountId: 'a1' },
    ],
    '/api/papers': [],
    '/api/ledger/opening-balances': { lines: [] },
    '/api/books/settings': { current: { accountCount: 3 } },
  };

  it('counts a line whose other side is booked, and a ready expense with no account to come out of', async () => {
    vi.stubGlobal('fetch', vi.fn(async (url: string) => (url in answers ? json(answers[url]) : json({ error: 'no' }, 500))));
    const waiting = await countWaiting();
    expect(waiting.lines).toBe(2);
    expect(waiting.expenses).toBe(1);
  });
});
