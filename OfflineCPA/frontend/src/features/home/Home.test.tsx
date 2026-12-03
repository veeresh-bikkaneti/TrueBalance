import { fireEvent, render, screen } from '@testing-library/react';

import { afterEach, describe, expect, it, vi } from 'vitest';

import type { Route } from '../../shared/route';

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
    expect(await screen.findByText(/Your screens:/)).toBeTruthy();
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
    await screen.findByText(/Your screens:/);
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
