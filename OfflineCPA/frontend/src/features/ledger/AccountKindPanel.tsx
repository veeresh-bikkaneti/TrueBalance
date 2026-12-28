import { useEffect, useState } from 'react';

import { ApiError, api } from '../../shared/api';

interface AccountKindRow {
  accountId: string;
  code: string;
  name: string;
  type: 'asset' | 'liability' | 'equity' | 'expense';
  kind: string;
  choices: string[];
}

// The server decides which kinds fit an account. These are only the words for them.
const WORDS: Record<string, { label: string; help: string }> = {
  bank: { label: 'Bank', help: 'Checking, savings or cash you can spend' },
  receivable: { label: 'Receivable', help: 'Customers still owe you this' },
  inventory: { label: 'Inventory', help: 'Goods on the shelf, waiting to be sold' },
  fixedAsset: { label: 'Fixed asset', help: 'Tools, machines or vehicles you keep for years' },
  accumulatedDepreciation: { label: 'Accumulated depreciation', help: 'Wear on equipment, written down each year' },
  creditCard: { label: 'Credit card', help: 'What you owe on a business card' },
  payable: { label: 'Payable', help: 'Bills that came in and are not paid yet' },
  payrollLiability: { label: 'Payroll liability', help: 'Money held back from paychecks, still to be sent in' },
  salesTaxPayable: { label: 'Sales tax payable', help: 'Sales tax imposed on the buyer that you collected, still to be sent in' },
  loan: { label: 'Loan', help: 'Borrowed money you pay back over time' },
  ownerDraws: { label: 'Owner draws', help: 'Money you took out for yourself' },
  ownerContributions: { label: 'Owner contributions', help: 'Your own money, put into the business' },
  meals: { label: 'Meals', help: 'Half of it counts toward taxes. Your CPA confirms what qualifies' },
  notSure: { label: 'Not sure', help: 'Leave it for your CPA to sort out' },
};
const TYPES = { asset: ['Asset', 'an asset'], liability: ['Liability', 'a liability'], equity: ['Equity', 'an equity account'], expense: ['Expense', 'an expense'] } as const;

/** TD-088: say what an account you added really holds, so reports stop calling it "Not sure what this is". */
export function AccountKindPanel({ onSaved }: { onSaved: () => Promise<void> }) {
  const [rows, setRows] = useState<readonly AccountKindRow[]>([]);
  const [picked, setPicked] = useState('');
  const [kind, setKind] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [saved, setSaved] = useState('');

  const load = async () => {
    const list = await api<AccountKindRow[]>('/ledger/account-kinds');
    setRows(Array.isArray(list) ? list : []);
  };
  const fail = (failure: unknown) => setError(failure instanceof ApiError ? failure.message : 'The account kinds could not be loaded.');
  useEffect(() => {
    load().catch(fail);
  }, []);

  if (rows.length === 0) return error === '' ? null : <p role="alert">{error}</p>;
  const row = rows.find((candidate) => candidate.accountId === picked);

  const pick = (accountId: string) => {
    setPicked(accountId);
    setKind(rows.find((candidate) => candidate.accountId === accountId)?.kind ?? '');
    setError('');
    setSaved('');
  };
  const save = async () => {
    if (!row) return;
    setBusy(true);
    setError('');
    try {
      await api(`/ledger/accounts/${row.accountId}/kind`, { method: 'PUT', body: { kind } });
      await load();
      await onSaved();
      setPicked('');
      setSaved(`${row.code} ${row.name} is now ${WORDS[kind]?.label ?? kind}.`);
    } catch (failure) {
      fail(failure);
    } finally {
      setBusy(false);
    }
  };

  return (
    <section aria-labelledby="ledger-kind-heading">
      <h2 id="ledger-kind-heading">Set an account&apos;s kind</h2>
      <label className="ledger-field">
        Account
        <select value={picked} onChange={(event) => pick(event.target.value)}>
          <option value="">Pick an account you added</option>
          {rows.map((candidate) => (
            <option key={candidate.accountId} value={candidate.accountId}>
              {candidate.code} {candidate.name} · {WORDS[candidate.kind]?.label ?? candidate.kind}
            </option>
          ))}
        </select>
      </label>
      {row && (
        <>
          <fieldset className="ledger-kinds">
            <legend>
              Kind for {row.code} {row.name} · Type: {TYPES[row.type][0]}. You only see kinds that fit {TYPES[row.type][1]}.
            </legend>
            {row.choices.map((choice) => (
              <label key={choice} className="ledger-kind">
                <input
                  type="radio"
                  name="ledger-kind"
                  aria-label={WORDS[choice]?.label ?? choice}
                  aria-describedby={`ledger-kind-${choice}`}
                  checked={kind === choice}
                  onChange={() => setKind(choice)}
                />
                <span>
                  {WORDS[choice]?.label ?? choice}
                  <small id={`ledger-kind-${choice}`}>{WORDS[choice]?.help}</small>
                </span>
              </label>
            ))}
          </fieldset>
          <div className="ledger-bar">
            <button type="button" className="btn" onClick={() => pick('')}>Back</button>
            <button type="button" className="btn btn-primary" disabled={busy} onClick={() => void save()}>Save kind</button>
          </div>
        </>
      )}
      {error && <p role="alert">{error}</p>}
      {saved && <p role="status" className="ledger-note">{saved}</p>}
    </section>
  );
}
