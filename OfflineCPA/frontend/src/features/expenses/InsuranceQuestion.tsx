import { useState } from 'react';

import { CandidateSelect } from '../../shared/EntryChoice';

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
  const inBooks = row.status === 'posted' || row.status === 'matched';

  return (
    <div role="group" aria-label={`Insurance for ${row.paidTo}`}>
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
      {row.insuranceAnswer === 'yes' && !inBooks && <small style={{ display: 'block' }}>Post this expense first.</small>}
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
