import { useState } from 'react';
import { money } from '../../shared/splits';
import type { HandLine, NotReadLine } from './api';
import { wordsOf } from './skippedWords';

export interface TypedLine {
  date: string;
  description: string;
  moneyIn: boolean;
  amount: number;
}

interface Props {
  lines: NotReadLine[];
  busy: boolean;
  /** Resolves true once the row is in the list to check. */
  onAdd: (line: number, typed: TypedLine) => Promise<boolean>;
  typed: HandLine[];
  onRemove: (line: number) => void;
}

const dayMonth = (iso: string) => new Date(`${iso}T00:00`).toLocaleDateString('en-GB', { day: 'numeric', month: 'short' });

/** BG-286: a line above the header, added by hand as drawn in docs/mockups/w5-toggle-and-picker.html. */
export function SkippedLines({ lines, busy, onAdd, typed, onRemove }: Props) {
  const [open, setOpen] = useState<number | null>(null);
  const [date, setDate] = useState('');
  const [description, setDescription] = useState('');
  const [way, setWay] = useState('');
  const [amount, setAmount] = useState('');
  if (lines.length === 0 && typed.length === 0) return null;

  const start = (line: NotReadLine) => {
    setOpen(line.skippedLine);
    setDate('');
    setDescription(wordsOf(line.text));
    setWay('');
    setAmount('');
  };
  const typedAmount = /^\d+(\.\d{1,2})?$/.test(amount.trim()) ? Number(amount) : 0;
  const ready = date !== '' && description.trim() !== '' && way !== '' && typedAmount > 0;

  return (
    <div className="skipped-lines panel-card">
      {lines.length > 0 && (
        <p className="banner warn">
          {lines.length === 1 ? '1 line above the header was skipped.' : `${lines.length} lines above the header were skipped.`}
        </p>
      )}
      {lines.map((line) => (
        <div key={line.skippedLine}>
          <div className="skipped-line">
            <span className="mono">{line.text}</span>
            <button type="button" className="btn btn-quiet" aria-label={`Add by hand: ${line.text}`} disabled={busy} onClick={() => start(line)}>
              Add by hand
            </button>
          </div>
          {open === line.skippedLine && (
            <form
              className="skipped-form"
              onSubmit={async (e) => {
                e.preventDefault();
                if (ready && (await onAdd(line.skippedLine!, { date, description: description.trim(), moneyIn: way === 'in', amount: typedAmount })))
                  setOpen(null);
              }}
            >
              <label>
                Date
                <input type="date" value={date} onChange={(e) => setDate(e.target.value)} />
              </label>
              <label>
                Description
                <input value={description} maxLength={200} onChange={(e) => setDescription(e.target.value)} />
              </label>
              <label>
                Money in or out
                <select value={way} onChange={(e) => setWay(e.target.value)}>
                  <option value="">Choose one</option>
                  <option value="in">Money in</option>
                  <option value="out">Money out</option>
                </select>
              </label>
              <label>
                Amount
                <input inputMode="decimal" value={amount} onChange={(e) => setAmount(e.target.value)} />
              </label>
              <p className="muted">
                You type the date, direction and amount yourself. Nothing is filled in from the line except the words, which stay
                masked. The row joins the list to check and is not posted until you press Post.
              </p>
              <div className="picker-actions">
                <button type="button" className="btn btn-quiet" onClick={() => setOpen(null)}>
                  Cancel
                </button>
                <button type="submit" className="btn btn-primary" disabled={!ready || busy}>
                  Add this row
                </button>
              </div>
            </form>
          )}
        </div>
      ))}
      {typed.length > 0 && <strong>Added by hand</strong>}
      {typed.map((row) => (
        <div key={row.line} className="skipped-line">
          <span>{`${row.date} ${row.description}, ${row.amount < 0 ? 'money out' : 'money in'} ${money(Math.abs(row.amount))}`}</span>
          <button type="button" className="btn btn-quiet" aria-label={`Remove typed line, ${dayMonth(row.date)}, ${money(Math.abs(row.amount))}`} disabled={busy} onClick={() => onRemove(row.line)}>
            Remove
          </button>
        </div>
      ))}
    </div>
  );
}
