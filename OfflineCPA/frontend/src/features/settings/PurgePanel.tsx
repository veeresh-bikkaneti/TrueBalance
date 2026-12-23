import { useCallback, useEffect, useState } from 'react';

import { ApiError } from '../../shared/api';

import { listLockedYears, previewPurgeOriginals, purgeOriginals, type PurgeResult } from './api';

function errorText(error: unknown): string {
  return error instanceof ApiError ? error.message : 'Something went wrong. Try again.';
}

function originalsWord(count: number): string {
  return count === 1 ? '1 original file' : `${count} original files`;
}

/**
 * Settings > Purge (BG-010): delete the vault's stored originals for one locked year. The
 * dropdown offers only locked years, the preview names what would go and what a kept receipt or
 * a waiting line still protects, and typing the year confirms — the same safety rule the
 * reopen-year screen uses.
 */
export function PurgePanel() {
  const [years, setYears] = useState<number[] | null>(null);
  const [year, setYear] = useState<number | null>(null);
  const [preview, setPreview] = useState<PurgeResult | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [banner, setBanner] = useState<string | null>(null);
  const [typed, setTyped] = useState('');
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    let active = true;
    listLockedYears()
      .then((next) => {
        if (!active) return;
        setYears(next);
        setYear(next[0] ?? null);
      })
      .catch((caught: unknown) => {
        if (active) setError(errorText(caught));
      });
    return () => {
      active = false;
    };
  }, []);

  const loadPreview = useCallback(async (chosen: number) => {
    try {
      const next = await previewPurgeOriginals(chosen);
      setPreview(next);
      setError(null);
    } catch (caught) {
      setPreview(null);
      setError(errorText(caught));
    }
  }, []);

  useEffect(() => {
    if (year === null) return;
    let active = true;
    setPreview(null);
    previewPurgeOriginals(year)
      .then((next) => {
        if (active) {
          setPreview(next);
          setError(null);
        }
      })
      .catch((caught: unknown) => {
        if (active) {
          setPreview(null);
          setError(errorText(caught));
        }
      });
    return () => {
      active = false;
    };
  }, [year]);

  const purge = async () => {
    if (year === null || typed !== String(year)) return;
    setBusy(true);
    setError(null);
    setBanner(null);
    try {
      const result = await purgeOriginals(year);
      setBanner(
        result.deleted === 0
          ? `Nothing was purged from ${year}: no original files were left to delete.`
          : `Purged ${originalsWord(result.deleted)} from ${year}. They cannot be recovered.`,
      );
      setTyped('');
      await loadPreview(year);
    } catch (caught) {
      setError(errorText(caught));
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="settings-panel" role="tabpanel" id="settings-panel-purge" aria-labelledby="settings-tab-purge">
      <p>
        Purging deletes the original files the vault stores for one locked year — the statements and scans you
        uploaded. Your books keep every posted number; only the stored files go, and a file a kept receipt or a
        waiting line still links to is never purged.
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

      {years === null && !error && <p>Loading…</p>}
      {years !== null && years.length === 0 && (
        <p className="settings-empty">Lock a year first: only a locked year's originals can be purged.</p>
      )}

      {years !== null && years.length > 0 && year !== null && (
        <div className="purge-main">
          <section className="panel" aria-labelledby="purge-year-heading">
            <h3 id="purge-year-heading">Purge a locked year's originals</h3>
            <label className="backups-field">
              <span>Year to purge</span>
              <select
                aria-label="Year to purge"
                value={year}
                disabled={busy}
                onChange={(event) => {
                  setYear(Number(event.target.value));
                  setTyped('');
                  setBanner(null);
                }}
              >
                {years.map((option) => (
                  <option key={option} value={option}>
                    {option}
                  </option>
                ))}
              </select>
            </label>

            {preview === null && !error && <p className="settings-hint">Checking what {year} would purge…</p>}
            {preview !== null && (
              <>
                <p className="settings-line">
                  {originalsWord(preview.count)} from {year} would be purged.
                </p>
                {preview.refused !== null && preview.refused.length > 0 && (
                  <table className="settings-table">
                    <caption className="settings-hint">Kept, because something still links them</caption>
                    <thead>
                      <tr>
                        <th scope="col">File</th>
                        <th scope="col">Why it stays</th>
                      </tr>
                    </thead>
                    <tbody>
                      {preview.refused.map((refused) => (
                        <tr key={refused.documentId}>
                          <td className="mono">{refused.fileName}</td>
                          <td>{refused.reason}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                )}
                <p className="backups-note">{preview.warning}</p>
              </>
            )}

            <label className="backups-field">
              <span>Type {year} to confirm</span>
              <input
                value={typed}
                autoComplete="off"
                placeholder={String(year)}
                aria-label={`Type ${year} to confirm`}
                onChange={(event) => setTyped(event.target.value)}
              />
              <span className="settings-hint">Purged files cannot be recovered.</span>
            </label>
            <div className="action-right">
              <button
                type="button"
                className="btn btn-danger"
                disabled={busy || typed !== String(year)}
                onClick={() => void purge()}
              >
                Purge {year} originals
              </button>
            </div>
          </section>

          <aside className="settings-side" aria-label="Before you purge">
            <h3>Before you purge</h3>
            <p className="settings-note">Purged files cannot be recovered. Your books keep every posted number either way.</p>
            <p className="settings-note">
              A file a kept receipt links to is never purged, and neither is a file with a line still waiting in Sort
              and post.
            </p>
            <p className="settings-note">Ask your CPA how long to keep tax records before you purge anything.</p>
          </aside>
        </div>
      )}
    </div>
  );
}
