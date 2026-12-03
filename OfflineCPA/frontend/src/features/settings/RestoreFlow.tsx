import { useState } from 'react';

import { ApiError } from '../../shared/api';

import {
  confirmRestore,
  downloadRemovedEntries,
  openRestore,
  type BackupBooksSummary,
  type BackupFileInfo,
  type ConfirmRestoreResult,
  type OpenRestoreResult,
} from './api';

function errorText(error: unknown): string {
  return error instanceof ApiError ? error.message : 'Something went wrong. Try again.';
}

function formatDate(utc: string): string {
  return new Date(utc).toLocaleString();
}

function summaryRows(summary: BackupBooksSummary): [string, string][] {
  const locked = summary.periods.filter((p) => p.isLocked).map((p) => p.name);
  return [
    ['Entries', String(summary.entries)],
    ['Last entry', summary.lastEntryDate ?? 'none'],
    ['Documents', String(summary.documents)],
    ['Locked periods', locked.length > 0 ? locked.join(', ') : 'none'],
    ['Total debits', String(summary.totalDebits)],
    ['Total credits', String(summary.totalCredits)],
  ];
}

/** The three restore steps: open the backup, compare, done. Nothing changes until step 2 is confirmed. */
export function RestoreFlow({ file, onClose }: { file: BackupFileInfo; onClose: () => void }) {
  const [step, setStep] = useState<1 | 2 | 3>(1);
  const [secret, setSecret] = useState('');
  const [recovery, setRecovery] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [opened, setOpened] = useState<OpenRestoreResult | null>(null);
  const [confirmation, setConfirmation] = useState('');
  const [reason, setReason] = useState('');
  const [done, setDone] = useState<ConfirmRestoreResult | null>(null);

  const madeDate = formatDate(file.madeAtUtc);

  const open = async () => {
    setBusy(true);
    setError(null);
    try {
      const result = await openRestore(file.fileName, secret, recovery);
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
      const result = await confirmRestore(opened.restoreId, confirmation, reason.trim() || null);
      setDone(result);
      setStep(3);
    } catch (caught) {
      setError(errorText(caught));
    } finally {
      setBusy(false);
    }
  };

  const compare = opened?.compare;
  const unlocks = compare?.periods.filter((p) => p.lockedInCurrent && !p.lockedInBackup) ?? [];
  const danger =
    compare && compare.removedEntries + compare.removedDocuments > 0
      ? `This restore will unlock ${unlocks.length > 0 ? unlocks.map((p) => p.name).join(', ') : 'no periods'} and take ${compare.removedEntries} entries and ${compare.removedDocuments} documents out of your books. You can get them back only by restoring the safety copy. If you have filed returns or given reports to your preparer for these periods, they will no longer match your books. The history of these changes stays in the safety copy only; keep it as long as you keep your records.`
      : compare && compare.returnedEntries + compare.returnedDocuments > 0
        ? `This restore brings back ${compare.returnedEntries} entries and ${compare.returnedDocuments} documents that are not in your books now. First a safety copy of your books as they are now is saved on this computer.`
        : 'This restore changes nothing in your books: both sides already match. First a safety copy of your books as they are now is saved on this computer.';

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
          <p className="settings-line">
            File: <span className="mono">{file.fileName}</span> (made {madeDate})
          </p>
          <fieldset className="backups-field">
            <legend>How do you open it?</legend>
            <label>
              <input type="radio" name="restore-secret" checked={!recovery} onChange={() => setRecovery(false)} />
              The passphrase my books had on {madeDate}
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
              <h3>The backup ({madeDate})</h3>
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
          <p role="alert" className="backups-danger">
            {danger}
          </p>
          {compare.removedEntries > 0 && (
            <p>
              <button
                type="button"
                className="btn btn-quiet"
                disabled={busy}
                onClick={() => downloadRemovedEntries(opened.restoreId)}
              >
                Save a list of the {compare.removedEntries} entries
              </button>
            </p>
          )}
          <label className="backups-field">
            <span>Type RESTORE to enable the button</span>
            <input
              type="text"
              value={confirmation}
              autoComplete="off"
              aria-label="Type RESTORE"
              onChange={(event) => setConfirmation(event.target.value)}
            />
          </label>
          <label className="backups-field">
            <span>Reason (optional, at most 200 characters)</span>
            <input
              type="text"
              value={reason}
              maxLength={200}
              aria-label="Reason (optional)"
              onChange={(event) => setReason(event.target.value)}
            />
          </label>
          <div className="actionbar">
            <p className="settings-hint">
              Your books lock after the restore; unlock with the backup's passphrase.
            </p>
            <div className="action-right">
              <button type="button" className="btn btn-quiet" onClick={onClose}>
                Cancel
              </button>
              <button
                type="button"
                className="btn btn-danger"
                disabled={busy || confirmation !== 'RESTORE'}
                onClick={confirm}
              >
                Replace my books with this backup
              </button>
            </div>
          </div>
        </section>
      )}

      {step === 3 && done && (
        <section className="panel" aria-labelledby="restore-done-heading">
          <h3 id="restore-done-heading">Done</h3>
          <p role="status">
            Restored, and the balances match the backup ({String(done.restoredTotalDebits)} debits,{' '}
            {String(done.restoredTotalCredits)} credits).
          </p>
          <p className="settings-line">The safety copy is on this computer: {done.safetyCopyFileName}. Copy it to your backup drive if you want to keep it.</p>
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
            </a>
          </div>
        </section>
      )}
    </div>
  );
}
