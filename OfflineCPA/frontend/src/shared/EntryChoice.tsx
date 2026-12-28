import { useEffect, useState } from 'react';

import { api, ApiError } from './api';
import { appDate } from './dates';
import { money } from './splits';

/** "Money posts once": post a new entry, or point at one already in the books. */
export type Entry = { mode: 'new' } | { mode: 'existing'; entryId: string };

interface Candidate {
  entryId: string;
  date: string;
  accountName: string;
  amount: number;
  memo: string;
}

export interface CandidateQuery {
  accountId: string;
  amount: number;
  date: string;
  /** 'tag' for a record that only marks an entry, such as an insurance deposit. */
  role?: 'tag';
}

/** Entries already in the books with the same amount, within 3 days. `query` is null until the fields are filled in. */
export function CandidateSelect({ query, value, onChange }: {
  query: CandidateQuery | null;
  value: string;
  onChange: (entryId: string) => void;
}) {
  const [found, setFound] = useState<{ url: string; list: Candidate[] } | null>(null);
  const [failed, setFailed] = useState('');
  const url = query
    ? `/links/candidates?accountId=${query.accountId}&amount=${query.amount}&date=${query.date}${query.role ? `&role=${query.role}` : ''}`
    : '';

  useEffect(() => {
    let active = true;
    setFailed('');
    if (url) {
      api<Candidate[]>(url)
        .then((list) => {
          if (active) setFound({ url, list });
        })
        .catch((error: unknown) => {
          if (active) setFailed(error instanceof ApiError ? error.message : 'Could not look in your books. Try again.');
        });
    }
    return () => {
      active = false;
    };
  }, [url]);

  if (!url) return <p className="muted">Enter the date, amount and account first.</p>;
  if (failed) return <p role="alert" className="error-line">{failed}</p>;
  if (found?.url !== url) return <p className="muted">Looking in your books…</p>;
  if (found.list.length === 0) return <p className="muted">No entry in your books has this amount within 3 days.</p>;
  return (
    <label>
      Entry already in books (same amount, within 3 days)
      <select value={value} onChange={(e) => onChange(e.target.value)}>
        <option value="">Choose one</option>
        {found.list.map((c) => (
          <option key={c.entryId} value={c.entryId}>
            {appDate(c.date)}, {c.accountName}, {money(c.amount)}
          </option>
        ))}
      </select>
    </label>
  );
}

export function EntryChoice({ value, onChange, query }: {
  value: Entry | null;
  onChange: (entry: Entry) => void;
  query: CandidateQuery | null;
}) {
  return (
    <fieldset>
      <legend>Money posts once. How should this one be recorded?</legend>
      <label>
        <input type="radio" name="entry-mode" checked={value?.mode === 'new'} onChange={() => onChange({ mode: 'new' })} />
        Post new entry
      </label>
      <label>
        <input
          type="radio"
          name="entry-mode"
          checked={value?.mode === 'existing'}
          onChange={() => onChange({ mode: 'existing', entryId: '' })}
        />
        Use an entry already in books
      </label>
      {value?.mode === 'existing' && (
        <CandidateSelect query={query} value={value.entryId} onChange={(entryId) => onChange({ mode: 'existing', entryId })} />
      )}
    </fieldset>
  );
}
