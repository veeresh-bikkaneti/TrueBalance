import { useEffect, useState } from 'react';

import { ApiError, api } from '../../shared/api';

import { listNetworkAttempts, type NetworkAttempts } from './api';

import { BackupsTab } from './BackupsTab';
import { PurgePanel } from './PurgePanel';

import { APP_VERSION } from '../../shared/version';

import './settings.css';

type Tab = 'network' | 'backups' | 'purge' | 'about';

const TABS: { id: Tab; label: string }[] = [
  { id: 'network', label: 'Network' },
  { id: 'backups', label: 'Backups' },
  { id: 'purge', label: 'Purge' },
  { id: 'about', label: 'About' },
];

function errorText(error: unknown): string {
  return error instanceof ApiError ? error.message : 'Something went wrong. Try again.';
}

/** Settings: the Network tab lists every attempt the offline gate recorded; Backups and Purge write. */
export function SettingsScreen() {
  const [tab, setTab] = useState<Tab>('network');
  const [data, setData] = useState<NetworkAttempts | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [vaultNote, setVaultNote] = useState<string | null>(null);
  const [passphrase, setPassphrase] = useState('');

  async function sweepPlain() {
    try {
      const body = await api<{ sentence?: string }>('/vault/processed-originals', { method: 'POST' });
      setVaultNote(body.sentence ?? 'Plain copies checked.');
    } catch (caught: unknown) {
      setVaultNote(errorText(caught));
    }
  }

  async function rotateKey() {
    try {
      const body = await api<{ sentence?: string }>('/vault/rotate-key', {
        method: 'POST',
        body: { passphrase },
      });
      setPassphrase('');
      setVaultNote(body.sentence ?? 'Data key rotated.');
    } catch (caught: unknown) {
      setVaultNote(errorText(caught));
    }
  }

  useEffect(() => {
    let active = true;
    listNetworkAttempts()
      .then((next) => {
        if (active) setData(next);
      })
      .catch((caught: unknown) => {
        if (active) setError(errorText(caught));
      });
    return () => {
      active = false;
    };
  }, []);

  return (
    <section className="settings" aria-labelledby="settings-heading">
      <h2 id="settings-heading">Settings</h2>
      <p>Everything TrueBalance does stays on this computer. If anything ever tries to reach the internet, it is stopped and listed here.</p>
      <div className="settings-vault">
        <button type="button" onClick={() => void sweepPlain()}>Remove plain copies</button>
        <label>
          Passphrase
          <input
            type="password"
            autoComplete="current-password"
            aria-label="Passphrase for key rotation"
            value={passphrase}
            onChange={(event) => setPassphrase(event.target.value)}
          />
        </label>
        <button type="button" onClick={() => void rotateKey()}>Rotate the data key</button>
        {vaultNote && <p role="status">{vaultNote}</p>}
      </div>

      <div className="settings-tabs" role="tablist" aria-label="Settings tabs">
        {TABS.map((item) => (
          <button
            key={item.id}
            type="button"
            role="tab"
            id={`settings-tab-${item.id}`}
            aria-selected={tab === item.id}
            aria-controls={`settings-panel-${item.id}`}
            className={tab === item.id ? 'settings-tab active' : 'settings-tab'}
            onClick={() => setTab(item.id)}
          >
            {item.label}
          </button>
        ))}
      </div>

      {tab === 'network' && (
        <div className="settings-panel" role="tabpanel" id="settings-panel-network" aria-labelledby="settings-tab-network">
          {error && <p role="alert" className="settings-error">{error}</p>}
          {data === null && !error && <p>Loading the network list…</p>}
          {data !== null && data.attempts.length === 0 && (
            <p className="settings-empty">TrueBalance never sends your books anywhere. The Windows web component that draws this window may send Microsoft its own diagnostic data; see Privacy.</p>
          )}
          {data !== null && data.attempts.length > 0 && (
            <div className="settings-net">
              <table className="settings-table">
                <caption className="settings-hint">Every attempt to reach the network, newest first</caption>
                <thead>
                  <tr>
                    <th scope="col">When</th>
                    <th scope="col">What tried</th>
                    <th scope="col">Where to</th>
                    <th scope="col">Result</th>
                  </tr>
                </thead>
                <tbody>
                  {data.attempts.map((attempt) => (
                    <tr key={`${attempt.occurredAtUtc}-${attempt.adapter}-${attempt.host}`}>
                      <td>{new Date(attempt.occurredAtUtc).toLocaleString()}</td>
                      <td>{attempt.adapter}</td>
                      <td className="mono">{attempt.host}</td>
                      <td>
                        <span className={`status-pill ${attempt.result === 'Blocked' ? 'warn' : 'ok'}`}>{attempt.result}</span>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
              <aside className="settings-side" aria-label="Network status">
                <h3>Network</h3>
                <p className="settings-line">Network switch: Off</p>
                <p className="settings-line">Integrations on: None</p>
                <p className="settings-line">Blocked: {data.blockedCount}</p>
                <p className="settings-line">Allowed: {data.allowedCount}</p>
                <p className="settings-note">
                  Only the name of what tried and the host are kept. No file, name or number from your books is ever in this list.
                </p>
              </aside>
            </div>
          )}
        </div>
      )}

      {tab === 'backups' && <BackupsTab />}

      {tab === 'purge' && <PurgePanel />}

      {tab === 'about' && (
        <div className="settings-panel" role="tabpanel" id="settings-panel-about" aria-labelledby="settings-tab-about">
          <p className="settings-line">App version: {APP_VERSION}</p>
        </div>
      )}
    </section>
  );
}
