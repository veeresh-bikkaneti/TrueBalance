import { useEffect, useState } from 'react';

import { ApiError } from '../../shared/api';
import { refreshVaultStatus } from '../../shared/vaultStatus';

import {
  confirmRestore,
  downloadRemovedEntries,
  openRestore,
  openRestoreFile,
  type BackupBooksSummary,
  type BackupFileInfo,
  type ConfirmRestoreResult,
  type OpenRestoreResult,
  type RestoreCompare,
} from './api';

function errorText(error: unknown): string {
  return error instanceof ApiError ? error.message : 'Something went wrong. Try again.';
}

function formatDate(utc: string): string {
  return new Date(utc).toLocaleString();
}

function money(amount: number): string {
  return (
    '$' +
    amount.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
  );
}

const safetyCopySentence =
  'First a safety copy of your books as they are now is saved on this computer. If it can\'t be saved, nothing is changed.';

function summaryRows(summary: BackupBooksSummary): [string, string][] {
  return [
    ['Entries', String(summary.entries)],
    ['Last entry', summary.lastEntryDate ?? 'none'],
    ['Documents', String(summary.documents)],
    ['Mileage trips', String(summary.trips ?? 0)],
    ['Expenses', String(summary.expenses ?? 0)],
    ['Vendors', String(summary.vendors ?? 0)],
    ['Payment links', String(summary.paymentLinks ?? 0)],
    ['Paper records', String(summary.paperRecords ?? 0)],
    ['Accounts', String(summary.accounts ?? 0)],
    ['Trial balance', `${money(summary.totalDebits)} = ${money(summary.totalCredits)}`],
    ['Net income to date', money(summary.netIncome)],
  ];
}

/** Every count that differs, as one phrase, e.g. "take 94 entries and 14 documents out of your books". */
function differingCounts(compare: RestoreCompare): string {
  const parts: string[] = [];
  const add = (count: number | undefined, singular: string, plural: string) => {
    if (count && count > 0) {
      parts.push(`${count} ${count === 1 ? singular : plural}`);
    }
  };
  add(compare.removedEntries, 'entry', 'entries');
  add(compare.removedDocuments, 'document', 'documents');
  add(compare.removedTrips, 'mileage trip', 'mileage trips');
  add(compare.removedExpenses, 'expense', 'expenses');
  add(compare.removedVendors, 'vendor', 'vendors');
  add(compare.removedPaymentLinks, 'payment link', 'payment links');
  add(compare.removedPaperRecords, 'paper record', 'paper records');
  add(compare.removedAccounts, 'account', 'accounts');
  return parts.length > 0 ? `take ${parts.join(' and ')} out of your books` : '';
}

function removalBanner(compare: RestoreCompare): string {
  const names = compare.lockedPeriodsToReopen ?? [];
  const lockTimes = compare.periods
    .filter((p) => p.lockedInCurrent && names.includes(p.name) && p.lockedAtUtc)
    .map((p) => `${p.name} (locked ${formatDate(p.lockedAtUtc!)})`);
  const unlockClause =
    compare.touchesLockedPeriods && names.length > 0
      ? `This restore will unlock ${lockTimes.length > 0 ? lockTimes.join(', ') : names.join(', ')} and `
      : '';
  const counts = differingCounts(compare);
  const countClause = counts.length > 0 ? `${counts}. ` : '';
  return `${unlockClause}${countClause}You can get them back only by restoring the safety copy. If you have filed returns or given reports to your preparer for these periods, they will no longer match your books. The change history written after the backup is kept in your books. ${safetyCopySentence}`;
}

function broughtBackBanner(compare: RestoreCompare): string {
  return `This restore brings back ${compare.returnedEntries} entries and ${compare.returnedDocuments} documents that are not in your books now. ${safetyCopySentence}`;
}

/**
 * The three restore steps: open the backup, compare, done. Nothing changes until step 2 is
 * confirmed with RESTORE typed — and, when the restore would reopen a locked period, with
 * UNLOCK and the period names typed too. With `filePath` set, the backup is opened by full
 * path instead of from the list (a new computer, a read-only USB stick).
 */
export function RestoreFlow({
  file,
  filePath,
  onClose,
}: {
  file?: BackupFileInfo;
  filePath?: string;
  onClose: () => void;
}) {
  const [step, setStep] = useState<1 | 2 | 3>(1);
  const [secret, setSecret] = useState('');
  const [recovery, setRecovery] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [opened, setOpened] = useState<OpenRestoreResult | null>(null);
  const [confirmation, setConfirmation] = useState('');
  const [unlockConfirmation, setUnlockConfirmation] = useState('');
  const [reason, setReason] = useState('');
  const [done, setDone] = useState<ConfirmRestoreResult | null>(null);

  const madeDate = file ? formatDate(file.madeAtUtc) : null;
  const noBooksYet = opened?.noBooksYet ?? false;

  const open = async () => {
    setBusy(true);
    setError(null);
    try {
      const result = filePath
        ? await openRestoreFile(filePath, secret, recovery)
        : await openRestore(file!.fileName, secret, recovery);
      setSecret(''); // the secret lives only in the field until it is sent
      setOpened(result);
      setStep(2);
    } catch (caught) {
      setError(errorText(caught));
    } finally {
      setBusy(false);
    }
  };

  const confirm = async () => {
    if (!opened) return;
    setBusy(true);
    setError(null);
    try {
      const result = await confirmRestore(
        opened.restoreId,
        noBooksYet ? '' : confirmation,
        unlockConfirmation.trim() || null,
        reason.trim() || null,
      );
      setDone(result);
      setStep(3);
      // A restore locks the books, so the header has to say so while this receipt is up.
      void refreshVaultStatus({ keepScreen: true });
    } catch (caught) {
      setError(errorText(caught));
    } finally {
      setBusy(false);
    }
  };

  // Leaving the receipt lets the shell take the person to the lock screen.
  const finished = done !== null;
  useEffect(() => {
    if (!finished) return undefined;
    return () => void refreshVaultStatus();
  }, [finished]);

  const compare = opened?.compare;
  const reopenNames = compare?.lockedPeriodsToReopen ?? [];
  const expectedUnlock = reopenNames.length > 0 ? `UNLOCK ${reopenNames.join(', ')}` : '';
  const needsUnlock = Boolean(compare?.touchesLockedPeriods) && reopenNames.length > 0;
  const allMatch =
    compare !== undefined &&
    compare.removedEntries + compare.removedDocuments + compare.returnedEntries + compare.returnedDocuments === 0 &&
    (compare.removedTrips ?? 0) + (compare.removedExpenses ?? 0) + (compare.removedVendors ?? 0) +
      (compare.removedPaymentLinks ?? 0) + (compare.removedPaperRecords ?? 0) + (compare.removedAccounts ?? 0) === 0 &&
    compare.periods.every((p) => p.lockedInCurrent === p.lockedInBackup && p.totalsSame);
  const danger = !compare
    ? ''
    : allMatch && !needsUnlock
      ? 'This restore changes nothing in your books. ' + safetyCopySentence
      : differingCounts(compare).length > 0 || needsUnlock
        ? removalBanner(compare)
        : broughtBackBanner(compare);

  const confirmReady = noBooksYet
    ? true
    : confirmation === 'RESTORE' && (!needsUnlock || unlockConfirmation === expectedUnlock);

  return (
    <div className="settings-panel">
      <ol className="steps" aria-label="Restore steps">
        <li aria-current={step === 1 ? 'step' : undefined}>
          <a href="#/settings" onClick={(event) => event.preventDefault()}>
            1. Open the backup
          </a>
        </li>
        <li aria-current={step === 2 ? 'step' : undefined}>
          <a href="#/settings" onClick={(event) => event.preventDefault()}>
            2. Compare
          </a>
        </li>
        <li aria-current={step === 3 ? 'step' : undefined}>
          <a href="#/settings" onClick={(event) => event.preventDefault()}>
            3. Done
          </a>
        </li>
      </ol>

      {error && (
        <p role="alert" className="settings-error">
          {error}
        </p>
      )}

      {step === 1 && (
        <section className="panel" aria-labelledby="restore-open-heading">
          <h3 id="restore-open-heading">Open the backup</h3>
          <p>Nothing changes in your books until you confirm on the next step.</p>

          {filePath ? (
            <p className="settings-line">
              Backup file: <span className="mono">{filePath}</span>
            </p>
          ) : (
            <p className="settings-line">
              File: <span className="mono">{file!.fileName}</span> (made {madeDate})
            </p>
          )}
          <fieldset className="backups-field">
            <legend>How do you open it?</legend>
            <label>
              <input type="radio" name="restore-secret" checked={!recovery} onChange={() => setRecovery(false)} />
              The passphrase my books had{madeDate ? ` on ${madeDate}` : ' when this backup was made'}
            </label>
            <label>
              <input type="radio" name="restore-secret" checked={recovery} onChange={() => setRecovery(true)} />
              The recovery code from then
            </label>
          </fieldset>
          <p className="settings-hint">A recovery code you have already used may not open this backup.</p>

          <label className="backups-field">
            <span>{recovery ? 'Recovery code' : 'Passphrase'}</span>
            <input
              type="password"
              value={secret}
              autoComplete="off"
              aria-label={recovery ? 'Recovery code' : 'Passphrase'}
              onChange={(event) => setSecret(event.target.value)}
            />
          </label>
          <p className="settings-hint">Typed here only; never saved or shown.</p>

          <div className="action-right">
            <button type="button" className="btn btn-quiet" onClick={onClose}>
              Cancel
            </button>
            <button
              type="button"
              className="btn btn-primary"
              disabled={busy || secret.length === 0}
              onClick={open}
            >
              Open and check
            </button>
          </div>
        </section>
      )}

      {step === 2 && opened && compare && (
        <section className="panel" aria-labelledby="restore-compare-heading">
          <h3 id="restore-compare-heading">Compare</h3>
          <p>The backup opened and every file in it matches. Here is what would change.</p>

          {noBooksYet ? (
            <>
              <div className="panel">
                <h3>The backup{madeDate ? ` (${madeDate})` : ''}</h3>
                <dl className="backups-dl">
                  {summaryRows(opened.backup).map(([label, value]) => (
                    <div key={label}>
                      <dt>{label}</dt>
                      <dd>{value}</dd>
                    </div>
                  ))}
                </dl>
              </div>
              <p className="settings-hint">
                There are no books on this computer yet, so nothing is replaced and no safety copy is needed. After
                the restore your books are locked; open them with the same passphrase or recovery code.
              </p>
            </>
          ) : (
            <>
              <div className="backups-compare">
                <div className="panel">
                  <h3>Your books now</h3>
                  <dl className="backups-dl">
                    {summaryRows(opened.current).map(([label, value]) => (
                      <div key={label}>
                        <dt>{label}</dt>
                        <dd>{value}</dd>
                      </div>
                    ))}
                  </dl>
                </div>
                <div className="panel">
                  <h3>The backup{madeDate ? ` (${madeDate})` : ''}</h3>
                  <dl className="backups-dl">
                    {summaryRows(opened.backup).map(([label, value]) => (
                      <div key={label}>
                        <dt>{label}</dt>
                        <dd>{value}</dd>
                      </div>
                    ))}
                  </dl>
                </div>
              </div>

              <table className="settings-table">
                <caption className="settings-hint">Periods and their lock state</caption>
                <thead>
                  <tr>
                    <th scope="col">Period</th>
                    <th scope="col">Your books now</th>
                    <th scope="col">The backup</th>
                    <th scope="col">Totals</th>
                  </tr>
                </thead>
                <tbody>
                  {compare.periods.map((p) => (
                    <tr key={`${p.name}-${p.startDate}`}>
                      <td>{p.name}</td>
                      <td>
                        {p.lockedInCurrent
                          ? `Locked ${p.lockedAtUtc ? formatDate(p.lockedAtUtc) : 'lock time not recorded'}`
                          : 'Not locked'}
                      </td>
                      <td>{p.lockedInBackup ? 'Locked' : 'Not locked'}</td>
                      <td>{p.totalsSame ? 'Same' : 'Different'}</td>
                    </tr>
                  ))}
                </tbody>
              </table>

              <p role="alert" className="backups-danger">
                {danger}
              </p>
            </>
          )}

          {compare.removedEntries > 0 && (
            <p>
              <button
                type="button"
                className="btn btn-quiet"
                disabled={busy}
                onClick={() => downloadRemovedEntries(opened.restoreId)}
              >
                Save a list of the {compare.removedEntries} entries
              </button>{' '}
              <span className="settings-hint">A CSV you can use to enter them again.</span>
            </p>
          )}

          {!noBooksYet && (
            <>
              <label className="backups-field">
                <span>Reason (optional, kept in the change history)</span>
                <input
                  type="text"
                  value={reason}
                  maxLength={200}
                  aria-label="Reason (optional, kept in the change history)"
                  placeholder="For example: computer failed, restoring last good copy"
                  onChange={(event) => setReason(event.target.value)}
                />
              </label>
              {needsUnlock && (
                <label className="backups-field">
                  <span>Type {expectedUnlock} to reopen {reopenNames.length > 1 ? 'them' : 'it'}</span>
                  <input
                    type="text"
                    value={unlockConfirmation}
                    autoComplete="off"
                    aria-label={`Type ${expectedUnlock} to reopen`}
                    onChange={(event) => setUnlockConfirmation(event.target.value)}
                  />
                  <span className="settings-hint">
                    Shown only when a restore would reopen a locked period. The change history keeps that it was
                    reopened.
                  </span>
                </label>
              )}
              <label className="backups-field">
                <span>Type RESTORE to continue</span>
                <input
                  type="text"
                  value={confirmation}
                  autoComplete="off"
                  aria-label="Type RESTORE to continue"
                  onChange={(event) => setConfirmation(event.target.value)}
                />
                <span className="settings-hint">{safetyCopySentence}</span>
              </label>
            </>
          )}

          <div className="actionbar">
            <p className="settings-hint">
              {noBooksYet
                ? 'After the restore your books are locked; unlock with the backup\'s passphrase.'
                : 'Your books lock after the restore; unlock with the backup\'s passphrase.'}
            </p>
            <div className="action-right">
              <button type="button" className="btn btn-quiet" onClick={onClose}>
                Cancel
              </button>
              <button
                type="button"
                className="btn btn-danger"
                disabled={busy || !confirmReady}
                onClick={confirm}
              >
                {noBooksYet ? 'Restore these books' : 'Replace my books with this backup'}
              </button>
            </div>
          </div>
        </section>
      )}

      {step === 3 && done && (
        <section className="panel" aria-labelledby="restore-done-heading">
          <h3 id="restore-done-heading">Done</h3>
          <p role="status">
            Restored, and the balances match the backup ({money(done.restoredTotalDebits)} debits,{' '}
            {money(done.restoredTotalCredits)} credits).
          </p>
          {done.restoredDebitBalances !== undefined && (
            <p className="settings-line">
              Trial balance{opened?.backup.lastEntryDate ? ` on ${opened.backup.lastEntryDate}` : ''}:{' '}
              {money(done.restoredDebitBalances)} = {money(done.restoredCreditBalances ?? 0)}, the same as the backup.
            </p>
          )}
          <p className="settings-line">
            Locked periods:{' '}
            {done.lockedPeriods.filter((p) => p.isLocked).map((p) => p.name).join(', ') || 'none'}
          </p>
          <p className="settings-line">
            Change history: &quot;Restored backup from {formatDate(done.backupMadeAtUtc)}&quot; added
            {done.reopenedLockedPeriods && done.reopenedPeriodNames?.length
              ? `, reopening ${done.reopenedPeriodNames.join(', ')}`
              : ''}
            {reason.trim() ? ', with your reason' : ''}.
          </p>
          {!done.noBooksYet && (
            <p className="settings-line">
              The safety copy is on this computer: {done.safetyCopyFileName}. Copy it to your backup drive if you want
              to keep it.
            </p>
          )}
          <p className="settings-line">
            Its recovery code is the one from {formatDate(done.backupMadeAtUtc)}; make a new one after you unlock.
          </p>

          {done.broughtUpToDate && (
            <p className="settings-line">
              This backup was made with TrueBalance {done.backupAppVersion} and was brought up to date.
            </p>
          )}
          <div className="action-right">
            <a className="btn btn-primary" href="#/vault">
              Unlock my books
            </a>{' '}
            <a className="btn btn-quiet" href="#/vault">
              Then make a new recovery code
            </a>
          </div>
        </section>
      )}
    </div>
  );
}
