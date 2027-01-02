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
export function CandidateSelect({ query, value, onChange, listPath = '/links/candidates', label = 'Entry already in books (same amount, within 3 days)' }: {
  query: CandidateQuery | null;
  value: string;
  onChange: (entryId: string) => void;
  /** The read route that lists the candidates. Guided flows also list pending bank lines, so they pass their own. */
  listPath?: string;
  label?: string;
}) {
  const [found, setFound] = useState<{ url: string; list: Candidate[] } | null>(null);
  const [failed, setFailed] = useState('');
  const url = query
    ? `${listPath}?accountId=${query.accountId}&amount=${query.amount}&date=${query.date}${query.role ? `&role=${query.role}` : ''}`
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

  const list = url && found?.url === url ? found.list : null;
  const said = () => {
    if (!url) return 'Enter the date, amount and account first.';
    if (failed) return '';
    if (!list) return 'Looking in your books…';
    if (list.length === 0) return 'No entry in your books has this amount within 3 days.';
    return list.length === 1 ? '1 entry found.' : `${list.length} entries found.`;
  };
  return (
    <>
    <p role="status" className="muted">{said()}</p>
    {failed && <p role="alert" className="error-line">{failed}</p>}
    {!failed && list && list.length > 0 && <label>
      {label}
      <select value={value} onChange={(e) => onChange(e.target.value)}>
        <option value="">Choose one</option>
        {list.map((c) => (
          <option key={c.entryId} value={c.entryId}>
            {appDate(c.date)}, {c.accountName}, {money(c.amount)}
          </option>
        ))}
      </select>
    </label>}
    </>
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
