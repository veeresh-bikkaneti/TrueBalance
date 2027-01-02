import { useRef, useState, type FormEvent, useEffect } from 'react';

import { ApiError } from '../../shared/api';
import { EntryChoice, type Entry } from '../../shared/EntryChoice';

import { recordMoneyIn, type Account } from './api';

const UNANSWERED: Entry | null = null;

/** Household books: income into a bank or cash account. Closed until asked for. */
export function MoneyIn({ accounts }: { accounts: Account[] }) {
  const [open, setOpen] = useState(false);
  const [date, setDate] = useState('');
  const [from, setFrom] = useState('');
  const [amountText, setAmountText] = useState('');
  const [into, setInto] = useState('');
  const [category, setCategory] = useState('');
  const [entry, setEntry] = useState<Entry | null>(UNANSWERED);
  const [error, setError] = useState('');
  const [done, setDone] = useState('');
  const [saving, setSaving] = useState(false);
  // A ref, not the state: a double click arrives before the button redraws as disabled.
  const busy = useRef(false);

  const trimmed = amountText.replace(/,/g, '').trim();
  const amount = /^\d+(\.\d{1,2})?$/.test(trimmed) ? Number(trimmed) : 0;
  // A changed date, amount or account makes the picked entry stale.
  const forgetPick = () => setEntry((e) => (e?.mode === 'existing' ? { mode: 'existing', entryId: '' } : e));

  const problem = (): string => {
    if (!date) return 'Choose the date you received it.';
    if (!from.trim()) return 'Enter who it came from.';
    if (amount <= 0) return 'Enter an amount, like 1500.00.';
    if (!into) return 'Choose the account it went into.';
    if (!category) return 'Choose a category.';
    if (!entry) return 'Choose how to record this one.';
    if (entry.mode === 'existing' && !entry.entryId) return 'Choose the entry already in your books.';
    return '';
  };

  // Opening starts at the first field, closing goes back to the button, and the first render moves nothing.
  const section = useRef<HTMLElement>(null);
  const wasOpen = useRef(false);
  useEffect(() => {
    if (open !== wasOpen.current) section.current?.querySelector<HTMLElement>(open ? 'input' : 'button')?.focus();
    wasOpen.current = open;
  }, [open]);

  const onSave = async (event: FormEvent) => {
    event.preventDefault();
    if (busy.current) return;
    setDone('');
    const found = problem();
    setError(found);
    if (found) return;
    busy.current = true;
    setSaving(true);
    if (!entry) return;
    try {
      await recordMoneyIn({ date, receivedFrom: from.trim(), amount, intoAccountId: into, categoryAccountId: category, entry });
      setDone(entry?.mode === 'new' ? 'Posted as a balanced entry.' : 'Saved with the entry already in your books.');
      setOpen(false);
      setDate('');
      setFrom('');
      setAmountText('');
      setEntry(UNANSWERED);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Something went wrong. Try again.');
    } finally {
      busy.current = false;
      setSaving(false);
    }
  };

  const options = (type: Account['type']) =>
    accounts.filter((a) => a.type === type && a.isActive).map((a) => (
      <option key={a.accountId} value={a.accountId}>
        {a.code} {a.name}
      </option>
    ));

  return (
    <section ref={section} className="money-in" aria-label="Money in">
      <h2>Money in</h2>
      <div role="status">{done && <p className="ok-line">{done}</p>}</div>
      {!open ? (
        <button type="button" className="btn btn-quiet" onClick={() => { setOpen(true); setDone(''); }}>
          Add money in
        </button>
      ) : (
        <form onSubmit={(e) => void onSave(e)} noValidate>
          {error && <p role="alert" className="error-line">{error}</p>}
          <label>
            Date
            <input type="date" value={date} onChange={(e) => { setDate(e.target.value); forgetPick(); }} />
          </label>
          <label>
            Received from
            <input value={from} onChange={(e) => setFrom(e.target.value)} />
          </label>
          <label>
            Amount ($)
            <input inputMode="decimal" value={amountText} onChange={(e) => { setAmountText(e.target.value); forgetPick(); }} />
          </label>
          <label>
            Into
            <select value={into} onChange={(e) => { setInto(e.target.value); forgetPick(); }}>
              <option value="">Choose one</option>
              {options('asset')}
            </select>
          </label>
          <label>
            Category
            <select value={category} onChange={(e) => setCategory(e.target.value)}>
              <option value="">Choose one</option>
              {options('revenue')}
            </select>
          </label>
          <EntryChoice
            value={entry}
            onChange={setEntry}
            query={into && date && amount > 0 ? { accountId: into, amount, date } : null}
          />
          <button type="submit" className="btn btn-primary" disabled={saving}>
            Save money in
          </button>
        </form>
      )}
    </section>
  );
}
