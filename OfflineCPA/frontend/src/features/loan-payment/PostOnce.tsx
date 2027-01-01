import { CandidateSelect, type CandidateQuery, type Entry } from '../../shared/EntryChoice';

/** "Money posts once": post a new entry, or use the bank line already in the books. Same copy as card payout. */
export function PostOnce({ name, value, onChange, query }: {
  name: string;
  value: Entry | null;
  onChange: (entry: Entry) => void;
  query: CandidateQuery | null;
}) {
  return (
    <fieldset className="gf-entry">
      <legend>Money posts once. How should this one be recorded?</legend>
      <label className="gf-check">
        <input type="radio" name={name} checked={value?.mode === 'new'} onChange={() => onChange({ mode: 'new' })} />
        Post new entry
      </label>
      <label className="gf-check">
        <input
          type="radio"
          name={name}
          checked={value?.mode === 'existing'}
          onChange={() => onChange({ mode: 'existing', entryId: '' })}
        />
        Use the bank line already imported
      </label>
      {value?.mode === 'existing' && (
        <CandidateSelect
          query={query}
          value={value.entryId}
          onChange={(entryId) => onChange({ mode: 'existing', entryId })}
          label="Bank line already in books (same amount, within 3 days)"
        />
      )}
    </fieldset>
  );
}
