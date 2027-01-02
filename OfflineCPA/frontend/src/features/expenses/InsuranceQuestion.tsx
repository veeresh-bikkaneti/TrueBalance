import { useEffect, useRef, useState } from 'react';

import { appDate } from '../../shared/dates';
import { CandidateSelect } from '../../shared/EntryChoice';
import { money } from '../../shared/splits';

import type { Account, ExpenseRow, InsuranceAnswer } from './api';

const ANSWERS: [InsuranceAnswer, string][] = [['yes', 'Yes'], ['no', 'No'], ['notYet', 'Not yet']];

/** Healthcare in household books: was it paid back, and which deposit did it? */
export function InsuranceQuestion({ row, accounts, onAnswer, onLink }: {
  row: ExpenseRow;
  accounts: Account[];
  onAnswer: (answer: InsuranceAnswer) => void;
  onLink: (depositEntryId: string) => Promise<boolean>;
}) {
  const [open, setOpen] = useState(false);
  const [into, setInto] = useState('');
  const [date, setDate] = useState('');
  const [amountText, setAmountText] = useState(row.amount.toFixed(2));
  const [entryId, setEntryId] = useState('');
  const amount = Number(amountText.replace(/,/g, ''));
  const group = useRef<HTMLDivElement>(null);
  const wasOpen = useRef(false);
  useEffect(() => {
    if (open) group.current?.querySelector('select')?.focus();
    else if (wasOpen.current) group.current?.focus();
    wasOpen.current = open;
  }, [open]);
  const linked = row.insuranceDeposit;
  const inBooks = !linked && (row.status === 'posted' || row.status === 'matched');

  return (
    <div ref={group} tabIndex={-1} role="group" aria-label={`Insurance for ${row.paidTo}`}>
      <small style={{ display: 'block' }}>Reimbursed by insurance?</small>
      <span className="choice-row">
        {ANSWERS.map(([answer, label]) => (
          <button
            key={answer}
            type="button"
            className={row.insuranceAnswer === answer ? 'fchip active' : 'fchip'}
            aria-pressed={row.insuranceAnswer === answer}
            onClick={() => onAnswer(answer)}
          >
            {label}
          </button>
        ))}
      </span>
      <small style={{ display: 'block' }}>
        Yes, for a cost from the same year: link the insurance deposit, so it lowers Healthcare. A later-year reimbursement
        may be income; ask your preparer.
      </small>
      {linked && (
        <strong style={{ display: 'block' }}>Insurance deposit linked: {appDate(linked.date)}, ${money(linked.amount)}</strong>
      )}
      {row.insuranceAnswer === 'yes' && !linked && !inBooks && <small style={{ display: 'block' }}>Post this expense first.</small>}
      {row.insuranceAnswer === 'yes' && inBooks && !open && (
        <button type="button" className="btn btn-quiet btn-sm" onClick={() => setOpen(true)}>
          Link the insurance deposit
        </button>
      )}
      {row.insuranceAnswer === 'yes' && inBooks && open && (
        <div>
          <label>
            Deposit went into
            <select value={into} onChange={(e) => { setInto(e.target.value); setEntryId(''); }}>
              <option value="">Choose one</option>
              {accounts.filter((a) => a.type === 'asset' && a.isActive).map((a) => (
                <option key={a.accountId} value={a.accountId}>{a.code} {a.name}</option>
              ))}
            </select>
          </label>
          <label>
            Deposit date
            <input type="date" value={date} onChange={(e) => { setDate(e.target.value); setEntryId(''); }} />
          </label>
          <label>
            Deposit amount ($)
            <input inputMode="decimal" value={amountText} onChange={(e) => { setAmountText(e.target.value); setEntryId(''); }} />
          </label>
          <CandidateSelect
            query={into && date && amount > 0 ? { accountId: into, amount, date, role: 'tag' } : null}
            value={entryId}
            onChange={setEntryId}
          />
          <button
            type="button"
            className="btn btn-primary"
            disabled={!entryId}
            onClick={() => void onLink(entryId).then((ok) => { if (ok) setOpen(false); })}
          >
            Link deposit
          </button>
        </div>
      )}
    </div>
  );
}
