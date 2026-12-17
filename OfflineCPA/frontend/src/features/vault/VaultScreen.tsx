import { useEffect, useState, useSyncExternalStore, type FormEvent } from 'react';
import { ApiError } from '../../shared/api';
import type { Route } from '../../shared/route';
import { getVaultStatus, loadVaultStatus, subscribeVaultStatus } from '../../shared/vaultStatus';
import { confirmRestore, openRestoreFile, type OpenRestoreResult } from '../../shared/backups';
import {
  changePassphrase,
  lockVault,
  makeRecoveryCode,
  recoverVault,
  secondsInWait,
  setupVault,
  unlockVault,
  waitMessage,
} from './api';
import { StepEyebrow } from '../../shared/StepEyebrow';
import './vault.css';

const mismatch = 'Those two passphrases don\'t match.';

function errorText(error: unknown): string {
  return error instanceof ApiError ? error.message : 'Something went wrong. Try again.';
}

/** Step 2. Passphrases and codes stay in this component and are cleared after every call. */
export function VaultScreen({ routes }: { routes: readonly Route[] }) {
  const status = useSyncExternalStore(subscribeVaultStatus, getVaultStatus, getVaultStatus);
  const [recovering, setRecovering] = useState(false);
  const [makeNewCode, setMakeNewCode] = useState(false);

  useEffect(() => {
    void loadVaultStatus();
  }, []);

  if (status.rollbackIncomplete) {
    return <RollbackIncomplete routes={routes} />;
  }
  if (status.unlocked) {
    return <OpenBooks routes={routes} makeNewCode={makeNewCode} />;
  }
  if (recovering) {
    return (
      <Recover
        routes={routes}
        onBack={() => setRecovering(false)}
        onReset={() => {
          setRecovering(false);
          setMakeNewCode(true);
        }}
      />
    );
  }
  if (!status.created) {
    return <FirstTime routes={routes} />;
  }
  return <Locked routes={routes} onRecover={() => setRecovering(true)} />;
}

/** While an interrupted restore's roll back has not finished: no setup, no unlock, just the state. */
function RollbackIncomplete({ routes }: { routes: readonly Route[] }) {
  return (
    <section>
      <StepEyebrow routes={routes} path="/vault" />
      <h2>Almost done putting your books back</h2>
      <p role="alert">
        TrueBalance couldn&apos;t finish putting your books back after an interrupted restore. Nothing was deleted.
        Close other programs and restart TrueBalance. Your safety copy is in the Safety copies folder.
      </p>
    </section>
  );
}

function FirstTime({ routes }: { routes: readonly Route[] }) {
  const [passphrase, setPassphrase] = useState('');
  const [again, setAgain] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [restoring, setRestoring] = useState(false);

  if (restoring) {
    return <NewComputerRestore onBack={() => setRestoring(false)} />;
  }

  async function onSubmit(event: FormEvent) {
    event.preventDefault();
    if (passphrase !== again) {
      setError(mismatch);
      return;
    }
    setBusy(true);
    setError(null);
    try {
      await setupVault(passphrase);
    } catch (caught) {
      setError(errorText(caught));
    } finally {
      setPassphrase('');
      setAgain('');
      setBusy(false);
    }
  }

  return (
    <section>
      <StepEyebrow routes={routes} path="/vault" />
      <h2>Lock your books with a passphrase</h2>
      <p>Your books are kept encrypted on this PC. Only this passphrase opens them. Nobody else has a copy, us included.</p>
      <form className="vault-form" onSubmit={onSubmit}>
        <div className="vault-field">
          <label htmlFor="vault-passphrase">Passphrase</label>
          <input
            id="vault-passphrase"
            type="password"
            autoComplete="off"
            spellCheck={false}
            value={passphrase}
            onChange={(event) => setPassphrase(event.target.value)}
            aria-describedby="vault-passphrase-hint"
          />
          <p id="vault-passphrase-hint" className="vault-hint">At least 12 characters. A few unrelated words work well.</p>
        </div>
        <div className="vault-field">
          <label htmlFor="vault-again">Type it again</label>
          <input
            id="vault-again"
            type="password"
            autoComplete="off"
            spellCheck={false}
            value={again}
            onChange={(event) => setAgain(event.target.value)}
          />
        </div>
        {error && <p role="alert" className="vault-error">{error}</p>}
        <button type="submit" disabled={busy}>Lock my books with this</button>
      </form>
      <aside className="vault-panel">
        <h3>Moving from another computer?</h3>
        <p className="vault-hint">
          Bring back your books from a TrueBalance backup file, for example on a USB drive.
        </p>
        <button type="button" onClick={() => setRestoring(true)}>
          Restore from a backup
        </button>
      </aside>
    </section>
  );
}

/** "Restore from a backup" on first run: open a .tbbackup by path, then restore these books into the empty data folder. */
function NewComputerRestore({ onBack }: { onBack: () => void }) {
  const [path, setPath] = useState('');
  const [secret, setSecret] = useState('');
  const [recovery, setRecovery] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [opened, setOpened] = useState<OpenRestoreResult | null>(null);
  const [done, setDone] = useState(false);

  async function open(event: FormEvent) {
    event.preventDefault();
    setBusy(true);
    setError(null);
    try {
      const result = await openRestoreFile(path.trim(), secret, recovery);
      setSecret('');
      setOpened(result);
    } catch (caught) {
      setError(errorText(caught));
    } finally {
      setBusy(false);
    }
  }

  async function restore() {
    if (!opened) return;
    setBusy(true);
    setError(null);
    try {
      await confirmRestore(opened.restoreId, '', null, null);
      setDone(true);
      await loadVaultStatus();
    } catch (caught) {
      setError(errorText(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <section>
      <h2>Restore from a backup</h2>
      {done ? (
        <p role="status">
          Your books are restored and locked. Open them with the same passphrase or recovery code.
        </p>
      ) : (
        <form className="vault-form" onSubmit={opened ? (event) => { event.preventDefault(); void restore(); } : open}>
          <div className="vault-field">
            <label htmlFor="restore-file">Backup file</label>
            <input
              id="restore-file"
              type="text"
              autoComplete="off"
              spellCheck={false}
              value={path}
              disabled={opened !== null}
              onChange={(event) => setPath(event.target.value)}
              aria-describedby="restore-file-hint"
            />
            <p id="restore-file-hint" className="vault-hint">
              Type or paste the full path to the .tbbackup file. A read-only USB drive works.
            </p>
          </div>
          {!opened && (
            <>
              <fieldset className="vault-field">
                <legend>Open with</legend>
                <label>
                  <input type="radio" name="restore-secret" checked={!recovery} onChange={() => setRecovery(false)} />
                  The passphrase my books had when this backup was made
                </label>
                <label>
                  <input type="radio" name="restore-secret" checked={recovery} onChange={() => setRecovery(true)} />
                  The recovery code from then
                </label>
              </fieldset>
              <div className="vault-field">
                <label htmlFor="restore-secret">{recovery ? 'Recovery code' : 'Passphrase'}</label>
                <input
                  id="restore-secret"
                  type="password"
                  autoComplete="off"
                  value={secret}
                  onChange={(event) => setSecret(event.target.value)}
                />
                <p className="vault-hint">Typed here only; never saved or shown.</p>
              </div>
            </>
          )}
          {opened && (
            <dl className="vault-summary">
              <dt>Made</dt>
              <dd>{new Date(opened.backupMadeAtUtc).toLocaleString()}</dd>
              <dt>Entries</dt>
              <dd>{opened.backup.entries}</dd>
              <dt>Documents</dt>
              <dd>{opened.backup.documents}</dd>
              <dt>Locked through</dt>
              <dd>
                {opened.backup.periods.filter((p) => p.isLocked).map((p) => p.name).join(', ') || 'none'}
              </dd>
              <dt>Trial balance</dt>
              <dd>
                ${opened.backup.totalDebits.toLocaleString('en-US', { minimumFractionDigits: 2 })} = $
                {opened.backup.totalCredits.toLocaleString('en-US', { minimumFractionDigits: 2 })}
              </dd>
            </dl>
          )}
          {opened && (
            <p className="vault-hint">
              There are no books on this computer yet, so nothing is replaced and no safety copy is needed. After the
              restore your books are locked; open them with the same passphrase or recovery code.
            </p>
          )}
          {error && <p role="alert" className="vault-error">{error}</p>}
          <div style={{ display: 'flex', gap: '8px', justifyContent: 'flex-end' }}>
            <button type="button" onClick={onBack} disabled={busy}>
              Cancel
            </button>
            {opened ? (
              <button type="submit" disabled={busy}>
                Restore these books
              </button>
            ) : (
              <button type="submit" disabled={busy || path.trim().length === 0 || secret.length === 0}>
                Open and check
              </button>
            )}
          </div>
        </form>
      )}
    </section>
  );
}

function Locked({ routes, onRecover }: { routes: readonly Route[]; onRecover: () => void }) {
  const [passphrase, setPassphrase] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [waitUntil, setWaitUntil] = useState<number | null>(null);
  const [now, setNow] = useState(() => Date.now());

  useEffect(() => {
    if (waitUntil === null) return undefined;
    const id = window.setInterval(() => {
      const next = Date.now();
      setNow(next);
      if (next >= waitUntil) setWaitUntil(null);
    }, 1000);
    return () => window.clearInterval(id);
  }, [waitUntil]);

  const remaining = waitUntil === null ? 0 : Math.max(0, Math.ceil((waitUntil - now) / 1000));
  const waiting = remaining > 0;

  async function onSubmit(event: FormEvent) {
    event.preventDefault();
    if (waiting || busy) return;
    setBusy(true);
    setError(null);
    try {
      await unlockVault(passphrase);
    } catch (caught) {
      if (caught instanceof ApiError && caught.status === 429) {
        const seconds = secondsInWait(caught.message) ?? 1;
        const started = Date.now();
        setNow(started);
        setWaitUntil(started + seconds * 1000);
      } else {
        setError(errorText(caught));
      }
    } finally {
      setPassphrase('');
      setBusy(false);
    }
  }

  return (
    <section>
      <StepEyebrow routes={routes} path="/vault" />
      <h2>Your books are locked</h2>
      <p>Enter your passphrase to open them on this computer.</p>
      <form className="vault-form" onSubmit={onSubmit}>
        <div className="vault-field">
          <label htmlFor="vault-unlock">Passphrase</label>
          <input
            id="vault-unlock"
            type="password"
            autoComplete="off"
            spellCheck={false}
            value={passphrase}
            onChange={(event) => setPassphrase(event.target.value)}
            aria-describedby={waiting || error ? 'vault-unlock-error' : undefined}
          />
        </div>
        {waiting && (
          <p id="vault-unlock-error" role="alert" className="vault-error" aria-live="polite">{waitMessage(remaining)}</p>
        )}
        {!waiting && error && (
          <p id="vault-unlock-error" role="alert" className="vault-error">{error}</p>
        )}
        <button type="submit" disabled={busy || waiting}>Open my books</button>
      </form>
      <p><a href="#/vault" onClick={(event) => { event.preventDefault(); onRecover(); }}>Forgot it? Use your recovery code</a></p>
    </section>
  );
}

function Recover({ routes, onBack, onReset }: { routes: readonly Route[]; onBack: () => void; onReset: () => void }) {
  const [code, setCode] = useState('');
  const [passphrase, setPassphrase] = useState('');
  const [again, setAgain] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function onSubmit(event: FormEvent) {
    event.preventDefault();
    if (passphrase !== again) {
      setError(mismatch);
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const result = await recoverVault(code, passphrase);
      if (result.makeNewCode) onReset();
    } catch (caught) {
      setError(errorText(caught));
    } finally {
      setCode('');
      setPassphrase('');
      setAgain('');
      setBusy(false);
    }
  }

  return (
    <section>
      <StepEyebrow routes={routes} path="/vault" />
      <h2>Reset with your recovery code</h2>
      <p>Type the code you wrote down and choose a new passphrase. The code works once.</p>
      <form className="vault-form" onSubmit={onSubmit}>
        <div className="vault-field">
          <label htmlFor="vault-code">Recovery code</label>
          <input
            id="vault-code"
            type="password"
            autoComplete="off"
            spellCheck={false}
            value={code}
            onChange={(event) => setCode(event.target.value)}
            aria-describedby="vault-code-hint"
          />
          <p id="vault-code-hint" className="vault-hint">8 groups of 4. Spaces don&apos;t matter.</p>
        </div>
        <div className="vault-field">
          <label htmlFor="vault-new">New passphrase</label>
          <input
            id="vault-new"
            type="password"
            autoComplete="off"
            spellCheck={false}
            value={passphrase}
            onChange={(event) => setPassphrase(event.target.value)}
          />
        </div>
        <div className="vault-field">
          <label htmlFor="vault-new-again">Type it again</label>
          <input
            id="vault-new-again"
            type="password"
            autoComplete="off"
            spellCheck={false}
            value={again}
            onChange={(event) => setAgain(event.target.value)}
          />
        </div>
        {error && <p role="alert" className="vault-error">{error}</p>}
        <button type="submit" disabled={busy}>Reset passphrase</button>
      </form>
      <p><a href="#/vault" onClick={(event) => { event.preventDefault(); onBack(); }}>Back</a></p>
    </section>
  );
}

function OpenBooks({ routes, makeNewCode }: { routes: readonly Route[]; makeNewCode: boolean }) {
  const next = routes.find((item) => item.path === '/intake');
  const nextHref = next ? `#${next.path}` : '#/folder';
  const [current, setCurrent] = useState('');
  const [nextPass, setNextPass] = useState('');
  const [again, setAgain] = useState('');
  const [changeError, setChangeError] = useState<string | null>(null);
  const [codePass, setCodePass] = useState('');
  const [codeError, setCodeError] = useState<string | null>(null);
  const [code, setCode] = useState<string | null>(null);
  const [wroteItDown, setWroteItDown] = useState(false);
  const [busy, setBusy] = useState(false);

  async function onChange(event: FormEvent) {
    event.preventDefault();
    if (nextPass !== again) {
      setChangeError(mismatch);
      return;
    }
    setBusy(true);
    setChangeError(null);
    try {
      await changePassphrase(current, nextPass);
    } catch (caught) {
      setChangeError(errorText(caught));
    } finally {
      setCurrent('');
      setNextPass('');
      setAgain('');
      setBusy(false);
    }
  }

  async function onCode(event: FormEvent) {
    event.preventDefault();
    setBusy(true);
    setCodeError(null);
    try {
      const result = await makeRecoveryCode(codePass);
      setCode(result.recoveryCode);
      setWroteItDown(false);
    } catch (caught) {
      setCodeError(errorText(caught));
    } finally {
      setCodePass('');
      setBusy(false);
    }
  }

  async function onLock() {
    setBusy(true);
    try {
      await lockVault();
    } finally {
      setBusy(false);
    }
  }

  return (
    <section className="vault-open">
      <StepEyebrow routes={routes} path="/vault" />
      <h2>Your books are open</h2>
      <p>They lock again when you close TrueBalance or press Lock now.</p>
      <form className="vault-box" onSubmit={onChange}>
        <h3>Change passphrase</h3>
        <div className="vault-field">
          <label htmlFor="vault-current">Current</label>
          <input id="vault-current" type="password" autoComplete="off" spellCheck={false} value={current} onChange={(event) => setCurrent(event.target.value)} />
        </div>
        <div className="vault-field">
          <label htmlFor="vault-change-new">New</label>
          <input id="vault-change-new" type="password" autoComplete="off" spellCheck={false} value={nextPass} onChange={(event) => setNextPass(event.target.value)} />
        </div>
        <div className="vault-field">
          <label htmlFor="vault-change-again">Type it again</label>
          <input id="vault-change-again" type="password" autoComplete="off" spellCheck={false} value={again} onChange={(event) => setAgain(event.target.value)} />
        </div>
        {changeError && <p role="alert" className="vault-error">{changeError}</p>}
        <button type="submit" disabled={busy}>Change it</button>
      </form>
      <form className="vault-box" onSubmit={onCode}>
        <h3>Recovery code</h3>
        <p>If you forget your passphrase, this code is the only way back in. A new code cancels the old one.</p>
        {makeNewCode && <p>Make a new recovery code. The one you just used no longer works.</p>}
        {code === null ? (
          <>
            <div className="vault-field">
              <label htmlFor="vault-code-pass">Your passphrase</label>
              <input id="vault-code-pass" type="password" autoComplete="off" spellCheck={false} value={codePass} onChange={(event) => setCodePass(event.target.value)} />
            </div>
            {codeError && <p role="alert" className="vault-error">{codeError}</p>}
            <button type="submit" disabled={busy}>Make a recovery code</button>
          </>
        ) : (
          <>
            <p className="mono vault-code">{code}</p>
            <p>Shown this once. Write it down and keep it with your tax papers. Anyone holding it can reset your passphrase.</p>
            <label className="vault-tick">
              <input type="checkbox" checked={wroteItDown} onChange={(event) => setWroteItDown(event.target.checked)} />
              I wrote it down
            </label>
            <button type="button" disabled={!wroteItDown} onClick={() => { setCode(null); setWroteItDown(false); }}>Hide the code</button>
          </>
        )}
      </form>
      <div className="vault-bar">
        <button type="button" onClick={() => void onLock()} disabled={busy}>Lock now</button>
        <a href={nextHref}>Next: choose a folder</a>
      </div>
      <p className="vault-note">Passphrases and codes are never stored, logged or put in the address bar</p>
    </section>
  );
}
