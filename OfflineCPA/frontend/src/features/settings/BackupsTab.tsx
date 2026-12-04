import { useCallback, useEffect, useState } from 'react';

import { ApiError } from '../../shared/api';

import {
  backupStatus,
  checkBackup,
  dismissSecondCopyTip,
  downloadReminderIcs,
  listBackups,
  makeBackup,
  setBackupFolder,
  setBackupReminder,
  type BackupFileInfo,
  type BackupStatus,
} from './api';

import { RestoreFlow } from './RestoreFlow';

function errorText(error: unknown): string {
  return error instanceof ApiError ? error.message : 'Something went wrong. Try again.';
}

function formatSize(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

function formatDate(utc: string): string {
  return new Date(utc).toLocaleString();
}

function pillClass(status: string): string {
  if (status === 'Checked') return 'status-pill ok';
  if (status === 'Damaged') return 'status-pill bad';
  return 'status-pill warn';
}

/** Settings > Backups: make, check and list backups, set the folder and reminder, and start a restore. */
export function BackupsTab() {
  const [status, setStatus] = useState<BackupStatus | null>(null);
  const [files, setFiles] = useState<BackupFileInfo[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [banner, setBanner] = useState<string | null>(null);
  const [folderInput, setFolderInput] = useState('');
  const [busy, setBusy] = useState(false);
  const [restoring, setRestoring] = useState<BackupFileInfo | null>(null);
  const [restorePath, setRestorePath] = useState<string | null>(null);
  const [pickingPath, setPickingPath] = useState(false);
  const [pathInput, setPathInput] = useState('');

  const refresh = useCallback(async () => {
    const [nextStatus, nextFiles] = await Promise.all([backupStatus(), listBackups()]);
    setStatus(nextStatus);
    setFiles(nextFiles);
  }, []);

  useEffect(() => {
    let active = true;
    refresh()
      .catch((caught: unknown) => {
        if (active) setError(errorText(caught));
      });
    return () => {
      active = false;
    };
  }, [refresh]);

  const run = async (action: () => Promise<unknown>) => {
    setBusy(true);
    setError(null);
    setBanner(null);
    try {
      await action();
      await refresh();
    } catch (caught) {
      setError(errorText(caught));
    } finally {
      setBusy(false);
    }
  };

  if (restoring) {
    return <RestoreFlow file={restoring} onClose={() => setRestoring(null)} />;
  }

  if (restorePath !== null) {
    return (
      <RestoreFlow
        filePath={restorePath}
        onClose={() => {
          setRestorePath(null);
          setPickingPath(false);
          setPathInput('');
        }}
      />
    );
  }

  return (
    <div className="settings-panel" role="tabpanel" id="settings-panel-backups" aria-labelledby="settings-tab-backups">
      <p>
        A backup is one locked file with your books, documents, templates and settings. Save it to any folder you
        like.
      </p>

      {banner && (
        <p role="status" className="backups-banner">
          {banner}
        </p>
      )}
      {error && (
        <p role="alert" className="settings-error">
          {error}
        </p>
      )}
      {status?.passphraseChangedSinceBackup && (
        <p role="status" className="backups-note">
          You changed your passphrase. Older backups still open with the old one. Make a new backup now.
        </p>
      )}

      <div className="backups-main">
        <section className="panel" aria-labelledby="backups-where-heading">
          <h3 id="backups-where-heading">Where backups go</h3>
          <label className="backups-field">
            <span>Backup folder</span>
            <input
              type="text"
              value={folderInput || status?.folder || ''}
              placeholder={status?.folder || 'Pick a folder'}
              aria-label="Backup folder"
              onChange={(event) => setFolderInput(event.target.value)}
            />
          </label>
          <p className="settings-hint">Any folder you choose: on this computer, a USB drive or another disk.</p>
          {status?.sameVolumeAsBooks && !status.tipDismissed && status.folder && (
            <p className="backups-tip">
              Tip: your backups are on the same drive as your books. A second copy somewhere else, like a USB drive or
              another disk, keeps you covered if that drive fails.
              <button
                type="button"
                className="btn btn-quiet"
                onClick={() => run(() => dismissSecondCopyTip(status.folder))}
              >
                Got it
              </button>
            </p>
          )}
          <div className="action-right">
            <button
              type="button"
              className="btn btn-quiet"
              disabled={busy || !folderInput || folderInput === status?.folder}
              onClick={() => run(async () => setBackupFolder(folderInput))}
            >
              Change folder
            </button>
            <button
              type="button"
              className="btn btn-primary"
              disabled={busy}
              onClick={() =>
                run(async () => {
                  const made = await makeBackup();
                  setBanner(
                    `Backup saved and checked. ${made.fileName} (${formatSize(made.sizeBytes)}). It opens, and every file in it matches.`,
                  );
                })
              }
            >
              Make a backup now
            </button>
          </div>
        </section>

        <section className="panel" aria-labelledby="backups-list-heading">
          <h3 id="backups-list-heading">Backups</h3>
          {files === null && !error && <p>Loading…</p>}
          {files !== null && files.length === 0 && (
            <p className="settings-empty">No backups yet. Make your first backup above.</p>
          )}
          {files !== null && files.length > 0 && (
            <table className="settings-table">
              <caption className="settings-hint">Every backup file in the backup folder and the safety copies</caption>
              <thead>
                <tr>
                  <th scope="col">Made</th>
                  <th scope="col">File</th>
                  <th scope="col">Size</th>
                  <th scope="col">Entries up to</th>
                  <th scope="col">Check</th>
                  <th scope="col">Actions</th>
                </tr>
              </thead>
              <tbody>
                {files.map((file) => (
                  <tr key={file.fileName} className={file.usable ? undefined : 'backups-dimmed'}>
                    <td>{formatDate(file.madeAtUtc)}</td>
                    <td className="mono">
                      {file.fileName}
                      {file.isSafetyCopy ? ' (safety copy)' : ''}
                    </td>
                    <td className="num">{formatSize(file.sizeBytes)}</td>
                    <td className="num">{file.entriesUpTo ?? 'Not known'}</td>
                    <td>
                      <span className={pillClass(file.checkStatus)}>
                        {file.checkStatus}
                        {file.checkedAtUtc ? ` ${formatDate(file.checkedAtUtc)}` : ''}
                      </span>
                    </td>
                    <td>
                      {file.usable && (
                        <>
                          <button type="button" className="btn btn-quiet" onClick={() => setRestoring(file)}>
                            Restore
                          </button>{' '}
                          <button
                            type="button"
                            className="btn btn-quiet"
                            disabled={busy}
                            onClick={() => run(async () => checkBackup(file.fileName))}
                          >
                            Check again
                          </button>
                        </>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
          <div className="action-right">
            <button type="button" className="btn btn-quiet" onClick={() => setPickingPath(true)}>
              Restore from another file…
            </button>
          </div>
          {pickingPath && (
            <>
              <label className="backups-field">
                <span>Backup file</span>
                <input
                  type="text"
                  value={pathInput}
                  placeholder="Full path to the .tbbackup file, for example on a USB drive"
                  aria-label="Backup file"
                  onChange={(event) => setPathInput(event.target.value)}
                />
                <span className="settings-hint">
                  Type or paste the full path to the .tbbackup file. A read-only USB drive works.
                </span>
              </label>
              <div className="action-right">
                <button
                  type="button"
                  className="btn btn-primary"
                  disabled={busy || pathInput.trim().length === 0}
                  onClick={() => setRestorePath(pathInput.trim())}
                >
                  Open this file
                </button>
              </div>
            </>
          )}
        </section>

        <aside className="settings-side" aria-label="How backups are locked">
          <h3>How backups are locked</h3>
          <p className="settings-line">
            Last backup:{' '}
            {status?.lastBackupAtUtc ? formatDate(status.lastBackupAtUtc) : 'none yet'}
          </p>
          <label className="backups-field">
            <span>Remind me after</span>
            <select
              aria-label="Remind me after"
              value={status?.reminderDays ?? 14}
              disabled={busy}
              onChange={(event) => run(() => setBackupReminder(Number(event.target.value)))}
            >
              <option value={7}>7 days</option>
              <option value={14}>14 days</option>
              <option value={30}>30 days</option>
              <option value={0}>Never</option>
            </select>
          </label>
          <button
            type="button"
            className="btn btn-quiet"
            disabled={busy || !status || status.reminderDays === 0}
            onClick={() => run(downloadReminderIcs)}
          >
            Add reminder to my calendar (.ics)
          </button>
          <p className="settings-note">
            Saves a small calendar file that repeats every {status?.reminderDays === 0 ? 0 : status?.reminderDays} days.
            Open it with any calendar app. Nothing is sent anywhere, and it holds no business name or numbers.
          </p>
          <p className="settings-note">
            A backup opens with the passphrase your books have on the day you make it, or the recovery code from then.
            Write the date next to your passphrase. After you change your passphrase, make a new backup.
          </p>
          <p className="settings-note">
            Every backup is checked right after it is written. Nothing leaves this computer unless you move the file.
          </p>
          <p className="settings-note">
            Anyone who has a backup file can try to guess your passphrase. Choose a long one, and keep the file
            somewhere safe.
          </p>
          <p className="settings-note">
            Keep backups as long as you keep your tax records; ask your preparer how long. A backup is for restoring
            this app. Give your preparer the reports, not this file.
          </p>
        </aside>
      </div>
    </div>
  );
}
