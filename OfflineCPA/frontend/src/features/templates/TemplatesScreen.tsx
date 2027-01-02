import { useCallback, useEffect, useState } from 'react';
import { ApiError, api } from '../../shared/api';
import './templates.css';
import { appDateTime } from '../../shared/dates';

interface TemplateRow {
  id: string;
  name: string;
  kindId: string;
  format: string;
  timesUsed: number;
  lastUsedUtc: string | null;
  layoutConfirmed: boolean;
}

const errorText = (error: unknown) =>
  error instanceof ApiError ? error.message : 'Something went wrong. Try again.';

/**
 * Saved paper templates, under Setup. Rename, fix the columns (BG-216) and delete; delete asks
 * inside the page, never with confirm(). "Fix columns" opens the paper inbox with this template
 * loaded, because the check screen is where a column map is corrected.
 */
export function TemplatesScreen() {
  const [templates, setTemplates] = useState<TemplateRow[]>([]);
  const [error, setError] = useState('');
  const [editing, setEditing] = useState<string | null>(null);
  const [draft, setDraft] = useState('');
  const [confirmDelete, setConfirmDelete] = useState<string | null>(null);

  const refresh = useCallback(async () => {
    try {
      setTemplates(await api<TemplateRow[]>('/templates'));
      setError('');
    } catch (err) {
      setError(errorText(err));
    }
  }, []);

  useEffect(() => {
    void refresh();
  }, [refresh]);

  const rename = async (id: string) => {
    try {
      await api(`/templates/${id}`, { method: 'PUT', body: { name: draft } });
      setEditing(null);
      await refresh();
    } catch (err) {
      setError(errorText(err));
    }
  };

  const remove = async (id: string) => {
    try {
      await api(`/templates/${id}`, { method: 'DELETE' });
      setConfirmDelete(null);
      await refresh();
    } catch (err) {
      setError(errorText(err));
    }
  };

  return (
    <div>
      {error && (
        <p role="alert" className="error-line">
          {error}
        </p>
      )}
      <ul className="tpl-list">
        {templates.map((t) => (
          <li key={t.id} className="tpl-row">
            {editing === t.id ? (
              <span className="tpl-edit">
                <input aria-label="New template name" value={draft} onChange={(e) => setDraft(e.target.value)} />
                <button type="button" className="btn btn-primary" onClick={() => void rename(t.id)}>
                  Save name
                </button>
              </span>
            ) : (
              <strong>{t.name}</strong>
            )}
            <span className="muted">
              {t.kindId} · {t.format} · read {t.timesUsed} times
              {t.lastUsedUtc ? ` · last ${appDateTime(t.lastUsedUtc)}` : ''}
            </span>
            <span className="tpl-actions">
              {editing === t.id ? null : (
                <button
                  type="button"
                  className="btn btn-quiet"
                  onClick={() => {
                    setEditing(t.id);
                    setDraft(t.name);
                    setConfirmDelete(null);
                  }}
                >
                  Rename
                </button>
              )}
              {t.kindId === 'statement' && (
              <button
                type="button"
                className="btn btn-quiet"
                aria-label={`Fix columns for ${t.name}`}
                onClick={() => {
                  window.location.hash = `#/papers?fix=${t.id}`;
                }}
              >
                Fix columns
              </button>
              )}
              {confirmDelete === t.id ? (
                <button type="button" className="btn btn-danger" onClick={() => void remove(t.id)}>
                  Confirm delete
                </button>
              ) : (
                <button
                  type="button"
                  className="btn btn-quiet"
                  onClick={() => {
                    setConfirmDelete(t.id);
                    setEditing(null);
                  }}
                >
                  Delete
                </button>
              )}
            </span>
          </li>
        ))}
        {templates.length === 0 && <li className="muted">No saved templates yet. Map a layout once in the Paper inbox.</li>}
      </ul>
    </div>
  );
}
