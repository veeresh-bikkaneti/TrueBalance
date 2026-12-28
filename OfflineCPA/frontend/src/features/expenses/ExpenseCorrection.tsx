import { useEffect, useRef, useState } from 'react';

import { ApiError } from '../../shared/api';

import type { ExpenseDetails, ExpenseRow } from './api';

export type Correction = 'edit' | 'delete';

const editNote = (row: ExpenseRow) => {
  if (row.status === 'posted') return 'Changing the amount or date reverses the old entry and posts one new one.';
  if (row.status === 'matched') return 'The entry already in your books stays as it is.';
  return null;
};

const deleteNote = (row: ExpenseRow) => {
  if (row.status === 'posted') {
    return 'A reversing entry takes this expense back out, and both entries stay in your books. A bank line matched to it is free to match again.';
  }
  if (row.status === 'matched') return 'The matched bank line and its entry stay in your books.';
  return 'This expense is not posted, so nothing in your books changes.';
};

/** The first thing wrong with what was typed, in words, and the field it sits in. */
const problemWith = (paidTo: string, amount: string, date: string): { field: 'paidTo' | 'amount' | 'date'; text: string } | null => {
  if (!paidTo.trim()) return { field: 'paidTo', text: 'Enter who you paid.' };
  if (!/^\d+(\.\d{1,2})?$/.test(amount) || Number(amount) <= 0) return { field: 'amount', text: 'Enter an amount, like 1500.00.' };
  if (!date) return { field: 'date', text: 'Choose the date you paid.' };
  return null;
};

/** Edit or delete one expense, right under its row. */
export function ExpenseCorrection({ row, mode, onMode, onSave, onDelete, onClose }: {
  row: ExpenseRow;
  mode: Correction;
  onMode: (mode: Correction) => void;
  onSave: (details: ExpenseDetails) => Promise<void>;
  onDelete: () => Promise<void>;
  onClose: () => void;
}) {
  const [paidTo, setPaidTo] = useState(row.paidTo);
  const [amount, setAmount] = useState(row.amount.toFixed(2));
  const [date, setDate] = useState(row.date);
  const [error, setError] = useState<{ field: string; text: string } | null>(null);
  const [busy, setBusy] = useState(false);
  const panel = useRef<HTMLDivElement>(null);
  const errorId = `correction-error-${row.id}`;

  // Opening, or moving from edit to delete, puts the keyboard where the reading starts.
  useEffect(() => {
    panel.current?.querySelector<HTMLElement>(mode === 'edit' ? 'input' : 'h3')?.focus();
  }, [mode]);

  const run = async (work: () => Promise<void>) => {
    setBusy(true);
    setError(null);
    try {
      await work();
    } catch (err) {
      setError({ field: '', text: err instanceof ApiError ? err.message : 'Something went wrong. Try again.' });
      setBusy(false);
    }
  };

  const save = () => {
    const plain = amount.replace(/[,\s]/g, '');
    const problem = problemWith(paidTo, plain, date);
    if (problem) {
      setError(problem);
      panel.current?.querySelector<HTMLElement>(`[name="${problem.field}"]`)?.focus();
      return;
    }
    void run(() => onSave({ paidTo: paidTo.trim(), amount: Number(plain), date }));
  };

  const invalid = (field: string) =>
    error?.field === field ? { 'aria-invalid': true, 'aria-describedby': errorId } : {};
  const note = editNote(row);

  return (
    <div ref={panel} role="group" aria-label={`${mode === 'edit' ? 'Edit' : 'Delete'} ${row.paidTo}`} className="correction">
      {mode === 'edit' ? (
        <form noValidate onSubmit={(e) => { e.preventDefault(); if (!busy) save(); }}>
          <label>
            Paid to
            <input name="paidTo" value={paidTo} maxLength={500} onChange={(e) => setPaidTo(e.target.value)} {...invalid('paidTo')} />
          </label>
          <label>
            Amount ($)
            <input name="amount" inputMode="decimal" value={amount} onChange={(e) => setAmount(e.target.value)} {...invalid('amount')} />
          </label>
          <label>
            Date
            <input name="date" type="date" value={date} onChange={(e) => setDate(e.target.value)} {...invalid('date')} />
          </label>
          {note && <p className="muted">{note}</p>}
          <div className="choice-row">
            <button type="submit" className="btn btn-primary" disabled={busy}>Save changes</button>
            <button type="button" className="btn btn-quiet" disabled={busy} onClick={onClose}>Cancel</button>
            <button type="button" className="btn btn-quiet" disabled={busy} onClick={() => { setError(null); onMode('delete'); }}>Delete</button>
          </div>
        </form>
      ) : (
        <>
          <h3 tabIndex={-1}>Delete expense?</h3>
          <p className="muted">{deleteNote(row)}</p>
          <div className="choice-row">
            <button type="button" className="btn btn-primary" disabled={busy} onClick={() => void run(onDelete)}>Delete expense</button>
            <button type="button" className="btn btn-quiet" disabled={busy} onClick={onClose}>Keep expense</button>
          </div>
        </>
      )}
      {error && <p role="alert" id={errorId} className="error-line">{error.text}</p>}
    </div>
  );
}
