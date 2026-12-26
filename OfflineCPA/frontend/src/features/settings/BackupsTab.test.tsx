import { fireEvent, render, screen, waitFor } from '@testing-library/react';

import { afterEach, describe, expect, it, vi } from 'vitest';

import { BackupsTab } from './BackupsTab';

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

const status = {
  folder: 'D:\\Backups',
  lastBackupAtUtc: '2026-12-01T08:00:00Z',
  reminderDays: 14,
  remindAfterUtc: null,
  daysSinceBackup: 3,
  reminderDue: false,
  lockedPeriodPending: null,
  sameVolumeAsBooks: false,
  tipDismissed: false,
  passphraseChangedSinceBackup: false,
};

const files = [
  {
    fileName: 'TrueBalance-2026-12-01-0800.tbbackup',
    madeAtUtc: '2026-12-01T08:00:00Z',
    sizeBytes: 2048,
    entriesUpTo: 12,
    checkStatus: 'Checked',
    checkedAtUtc: '2026-12-01T08:00:05Z',
    isSafetyCopy: false,
    usable: true,
  },
  {
    fileName: 'TrueBalance-2026-11-01-0800.tbbackup',
    madeAtUtc: '2026-11-01T08:00:00Z',
    sizeBytes: 1024,
    entriesUpTo: null,
    checkStatus: 'Damaged',
    checkedAtUtc: null,
    isSafetyCopy: false,
    usable: false,
  },
];

const opened = {
  restoreId: 'abc123',
  backup: {
    entries: 2, lastEntryDate: '2026-11-20', documents: 1,
    periods: [{ name: 'Fake Period 2026', startDate: '2026-01-01', endDate: '2026-12-31', isLocked: false, lockedAtUtc: null, total: 175 }],
    totalDebits: 175, totalCredits: 175, netIncome: 0, entryIds: ['e1', 'e2'], documentNames: ['a.pdf.enc'],
  },
  current: {
    entries: 3, lastEntryDate: '2026-11-20', documents: 2,
    periods: [{ name: 'Fake Period 2026', startDate: '2026-01-01', endDate: '2026-12-31', isLocked: true, lockedAtUtc: '2026-12-01T09:00:00Z', total: 1174 }],
    totalDebits: 1174, totalCredits: 1174, netIncome: 0, entryIds: ['e1', 'e2', 'e3'], documentNames: ['a.pdf.enc', 'b.pdf.enc'],
  },
  compare: {
    removedEntries: 1, removedDocuments: 1, returnedEntries: 0, returnedDocuments: 0,
    removedTrips: 0, removedExpenses: 0, removedVendors: 0, removedPaymentLinks: 0, removedPaperRecords: 0, removedAccounts: 0,
    touchesLockedPeriods: true, lockedPeriodsToReopen: ['Fake Period 2026'],
    periods: [{ name: 'Fake Period 2026', startDate: '2026-01-01', endDate: '2026-12-31', lockedInCurrent: true, lockedAtUtc: '2026-12-01T09:00:00Z', lockedInBackup: false, totalsSame: false }],
  },
  backupAppVersion: '2.0.0-test',
  broughtUpToDate: false,
  backupMadeAtUtc: '2026-12-01T08:00:00Z',
};

function stubFetch(overrides: (url: string, init?: RequestInit) => Response | undefined) {
  const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
    const custom = overrides(url, init);
    if (custom) return custom;
    if (String(url).startsWith('/api/backups/status')) return json(status);
    if (String(url).startsWith('/api/backups/restore/open')) return json(opened);
    if (String(url).includes('/confirm')) return json({ restoredTotalDebits: 175, restoredTotalCredits: 175, lockedPeriods: [], safetyCopyFileName: 's.tbbackup', broughtUpToDate: false, backupAppVersion: '2.0.0-test', backupMadeAtUtc: '2026-12-01T08:00:00Z' });
    if (String(url) === '/api/backups' && (!init || init.method === 'GET')) return json(files);
    if (String(url) === '/api/backups' && init?.method === 'POST') return json({ fileName: 'TrueBalance-2026-12-04-1000.tbbackup', sizeBytes: 4096, entriesUpTo: 12, documents: 1, madeAtUtc: '2026-12-04T10:00:00Z' });
    return json({ error: 'unexpected ' + url }, 500);
  });
  vi.stubGlobal('fetch', fetchMock);
  return fetchMock;
}

afterEach(() => {
  vi.unstubAllGlobals();
});

describe('BackupsTab', () => {
  it('lists the backup files with their check pills; a damaged row has no Restore button', async () => {
    stubFetch(() => undefined);
    render(<BackupsTab />);

    expect(await screen.findByText('TrueBalance-2026-12-01-0800.tbbackup')).toBeTruthy();
    expect(screen.getAllByText(/Checked/).length).toBeGreaterThan(0);
    expect(screen.getByText('Damaged')).toBeTruthy();
    expect(screen.getAllByRole('button', { name: 'Restore' })).toHaveLength(1);
    expect(screen.getByRole('button', { name: 'Make a backup now' })).toBeTruthy();
    expect(screen.getByText(/A backup is one locked file/)).toBeTruthy();
  });

  it('shows the success banner after making a backup', async () => {
    stubFetch(() => undefined);
    render(<BackupsTab />);

    fireEvent.click(await screen.findByRole('button', { name: 'Make a backup now' }));
    expect(await screen.findByText(/Backup saved and checked/)).toBeTruthy();
    expect(screen.getByText(/It opens, and every file in it matches/)).toBeTruthy();
  });

  it('walks the restore steps: open, compare with the danger banner, confirm needs RESTORE, done', async () => {
    stubFetch(() => undefined);
    render(<BackupsTab />);

    fireEvent.click(await screen.findByRole('button', { name: 'Restore' }));
    expect(await screen.findByText('Open the backup')).toBeTruthy();
    expect(screen.getByText('Nothing changes in your books until you confirm on the next step.')).toBeTruthy();

    fireEvent.change(screen.getByLabelText('Passphrase'), { target: { value: 'fake passphrase for tests' } });
    fireEvent.click(screen.getByRole('button', { name: 'Open and check' }));

    expect(await screen.findByText('Compare')).toBeTruthy();
    expect(screen.getByText(/The backup opened and every file in it matches/)).toBeTruthy();
    // The banner names the unlock and every differing count, and ends with the safety-copy sentence.
    expect(screen.getByText(/This restore will unlock Fake Period 2026 \(locked .*\) and take 1 entry and 1 document out of your books/)).toBeTruthy();
    expect(screen.getAllByText(/If it can't be saved, nothing is changed\./).length).toBeGreaterThan(0);
    // The period table shows the lock time.
    expect(screen.getAllByText(/Locked/).length).toBeGreaterThan(0);
    expect(screen.getByText('Different')).toBeTruthy();
    expect(screen.getByText(/Your books lock after the restore/)).toBeTruthy();

    const confirmButton = screen.getByRole('button', { name: 'Replace my books with this backup' }) as HTMLButtonElement;
    expect(confirmButton.disabled).toBe(true);
    fireEvent.change(screen.getByLabelText('Type RESTORE to continue'), { target: { value: 'RESTORE' } });
    // RESTORE alone is not enough while the restore would reopen a locked period.
    expect(confirmButton.disabled).toBe(true);
    fireEvent.change(screen.getByLabelText('Type UNLOCK Fake Period 2026 to reopen'), { target: { value: 'UNLOCK Fake Period 2026' } });
    expect(confirmButton.disabled).toBe(false);
    fireEvent.click(confirmButton);

    expect(await screen.findByText(/Restored, and the balances match the backup/)).toBeTruthy();
    // The header reads this status, so it says locked as soon as the restore is done.
    expect(vi.mocked(fetch).mock.calls.some(([url]) => String(url) === '/api/vault/status')).toBe(true);
    expect(screen.getByRole('link', { name: 'Unlock my books' })).toBeTruthy();
    expect(screen.getByRole('link', { name: 'Then make a new recovery code' })).toBeTruthy();
  });

  it('shows the server error message as a banner on the step where it happens', async () => {
    stubFetch((url) => {
      if (String(url).startsWith('/api/backups/restore/open')) {
        return json({ error: 'That passphrase does not open this backup. Try the one your books had on Dec 1, or the recovery code from then.' }, 400);
      }
      return undefined;
    });
    render(<BackupsTab />);

    fireEvent.click(await screen.findByRole('button', { name: 'Restore' }));
    fireEvent.change(await screen.findByLabelText('Passphrase'), { target: { value: 'wrong fake passphrase' } });
    fireEvent.click(screen.getByRole('button', { name: 'Open and check' }));

    expect((await screen.findByRole('alert')).textContent).toContain('That passphrase does not open this backup');
  });

  it('shows the second-copy tip only when the folder is on the same drive, and Got it hides it', async () => {
    let dismissed = false;
    const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
      if (String(url).startsWith('/api/backups/tip-dismissed')) {
        dismissed = true;
        return json({ dismissed: true });
      }
      if (String(url).startsWith('/api/backups/status')) return json({ ...status, sameVolumeAsBooks: true, tipDismissed: dismissed });
      if (String(url) === '/api/backups' && (!init || init.method === 'GET')) return json(files);
      return json({ error: 'unexpected' }, 500);
    });
    vi.stubGlobal('fetch', fetchMock);
    render(<BackupsTab />);

    expect(await screen.findByText(/same drive as your books/)).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: 'Got it' }));
    await waitFor(() => expect(screen.queryByText(/same drive as your books/)).toBeNull());
  });
});
