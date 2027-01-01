import { useEffect, useMemo, useState } from 'react';

import type { Entry } from '../../shared/EntryChoice';
import { appDate } from '../../shared/dates';
import { PostingPreview } from '../../shared/PostingPreview';
import { candidateQuery, dollars, errorText, usd, usePreview } from '../../shared/guided/helpers';
import { PostOnce } from '../../shared/guided/PostOnce';
import {
  getCustomerMoney,
  previewDeposit,
  previewDepositEarned,
  saveDeposit,
  saveDepositEarned,
  type CustomerMoneyOverview,
  type DepositBody,
  type DepositEarnedBody,
} from './api';

type Status = 'held' | 'earned';

interface DepositDraft {
  status: Status;
  customer: string;
  date: string;
  amount: string;
  bankId: string;
  entry: Entry | null;
  heldId: string;
  earnedDate: string;
  salesId: string;
}

const DEPOSIT_EMPTY: DepositDraft = {
  status: 'held',
  customer: '',
  date: '',
  amount: '',
  bankId: '',
  entry: null,
  heldId: '',
  earnedDate: '',
  salesId: '',
};

/** A deposit taken in before the work: Dr the bank, Cr 2500 Customer Deposits. Not income yet. */
function heldBody(draft: DepositDraft, amount: number | null): DepositBody | null {
  if (amount === null || amount <= 0 || !draft.customer.trim() || !draft.date || !draft.bankId || draft.entry === null) return null;
  if (draft.entry.mode === 'existing' && draft.entry.entryId === '') return null;
  return { date: draft.date, customer: draft.customer.trim(), amount, bankAccountId: draft.bankId, entry: draft.entry };
}

/** Mark as earned: the held deposit moves from 2500 to income once. No bank line, so no entry choice. */
function earnedBody(draft: DepositDraft): DepositEarnedBody | null {
  if (!draft.heldId || !draft.earnedDate || !draft.salesId) return null;
  return { date: draft.earnedDate, depositEntryId: draft.heldId, salesAccountId: draft.salesId };
}

/** Customer deposit: the customer paid before the work. The money is held until Mark as earned. */
export function DepositFlow() {
  const [overview, setOverview] = useState<CustomerMoneyOverview | null>(null);
  const [loadError, setLoadError] = useState('');
  const [draft, setDraft] = useState<DepositDraft>(DEPOSIT_EMPTY);
  const [saving, setSaving] = useState(false);
  const [saveError, setSaveError] = useState('');
  const [savedText, setSavedText] = useState('');

  useEffect(() => {
    let active = true;
    getCustomerMoney()
      .then((data) => {
        if (active) setOverview(data);
      })
      .catch((error: unknown) => {
        if (active) setLoadError(errorText(error));
      });
    return () => {
      active = false;
    };
  }, []);

  const set = <K extends keyof DepositDraft>(field: K, value: DepositDraft[K]) => setDraft((current) => ({ ...current, [field]: value }));

  const amount = dollars(draft.amount);
  const held = overview?.heldDeposits.find((d) => d.entryId === draft.heldId);
  const heldRequest = useMemo(() => (draft.status === 'held' ? heldBody(draft, amount) : null), [draft, amount]);
  const earnRequest = useMemo(() => (draft.status === 'earned' ? earnedBody(draft) : null), [draft]);
  const heldPreview = usePreview(heldRequest, previewDeposit);
  const earnPreview = usePreview(earnRequest, previewDepositEarned);
  const active = draft.status === 'held' ? heldPreview : earnPreview;
  const request = draft.status === 'held' ? heldRequest : earnRequest;
  const canSave = active.preview !== null && active.preview.entry.balances && !saving;

  // Only a new deposit has a bank line to match. Mark as earned moves money inside the books.
  const query = draft.status === 'held' && amount !== null && draft.bankId ? candidateQuery(draft.bankId, amount, draft.date) : null;

  const finish = (text: string) => {
    setSavedText(text);
    setDraft(DEPOSIT_EMPTY);
    setSaving(false);
    // A held deposit joins or leaves the held list, so read the overview again.
    getCustomerMoney()
      .then(setOverview)
      .catch((error: unknown) => setLoadError(errorText(error)));
  };

  const save = async () => {
    if (!canSave) return;
    setSaving(true);
    setSaveError('');
    try {
      if (heldRequest) {
        await saveDeposit(heldRequest);
        finish(`Saved. ${usd(heldRequest.amount)} is held in 2500 Customer Deposits until the work is done.`);
      } else if (earnRequest && held) {
        await saveDepositEarned(earnRequest);
        finish(`Saved. ${usd(held.amount)} is income now.`);
      }
    } catch (error: unknown) {
      setSaveError(errorText(error));
      setSaving(false);
    }
  };

  return (
    <>
      {loadError && <p role="alert" className="error-line">{loadError}</p>}
      {savedText && <p role="status" className="muted">{savedText}</p>}
      {overview === null ? (
        !loadError && <p className="muted">Loading…</p>
      ) : (
        <>
          <h3>A customer paid before I did the work</h3>
          <div className="gf-fields">
            <label className="gf-field">
              What now?
              <select value={draft.status} onChange={(e) => set('status', e.target.value as Status)}>
                <option value="held">Take the money in, held until the work is done</option>
                <option value="earned">Mark a held deposit as earned</option>
              </select>
            </label>
            {draft.status === 'held' ? (
              <>
                <label className="gf-field">
                  Customer
                  <input type="text" value={draft.customer} onChange={(e) => set('customer', e.target.value)} />
                </label>
                <label className="gf-field">
                  Date received
                  <input type="date" value={draft.date} onChange={(e) => set('date', e.target.value)} />
                </label>
                <label className="gf-field">
                  Amount received ($)
                  <input type="text" inputMode="decimal" value={draft.amount} onChange={(e) => set('amount', e.target.value)} />
                </label>
                <label className="gf-field">
                  Bank or card account
                  <select value={draft.bankId} onChange={(e) => set('bankId', e.target.value)}>
                    <option value="">Choose one</option>
                    {overview.bankAccounts.map((account) => (
                      <option key={account.accountId} value={account.accountId}>{account.code} {account.name}</option>
                    ))}
                  </select>
                </label>
              </>
            ) : (
              <>
                <label className="gf-field">
                  Held deposit
                  <select value={draft.heldId} onChange={(e) => set('heldId', e.target.value)}>
                    <option value="">Choose one</option>
                    {overview.heldDeposits.map((d) => (
                      <option key={d.entryId} value={d.entryId}>{appDate(d.date)}, {d.customer}, {usd(d.amount)}</option>
                    ))}
                  </select>
                </label>
                <label className="gf-field">
                  Date the work was done
                  <input type="date" value={draft.earnedDate} onChange={(e) => set('earnedDate', e.target.value)} />
                </label>
                <label className="gf-field">
                  Income account
                  <select value={draft.salesId} onChange={(e) => set('salesId', e.target.value)}>
                    <option value="">Choose one</option>
                    {overview.incomeAccounts.map((account) => (
                      <option key={account.accountId} value={account.accountId}>{account.code} {account.name}</option>
                    ))}
                  </select>
                </label>
              </>
            )}
          </div>
          {draft.status === 'held' && (
            <p className="muted">It goes to 2500 Customer Deposits, not to income, until you mark it as earned.</p>
          )}
          {draft.status === 'earned' && overview.heldDeposits.length === 0 && (
            <p className="muted">No customer deposit is held. Take one in first.</p>
          )}
          {draft.status === 'earned' && held && (
            <p className="muted">{usd(held.amount)} moves from 2500 Customer Deposits to income once. No bank account changes.</p>
          )}

          {draft.status === 'held' && (
            <PostOnce name="deposit-entry" value={draft.entry} onChange={(entry) => set('entry', entry)} query={query} />
          )}

          {request !== null && active.checking && <p className="muted">Checking the entry…</p>}
          {active.preview !== null && (
            <PostingPreview
              lines={active.preview.entry.lines}
              debit={active.preview.entry.debit}
              credit={active.preview.entry.credit}
              balances={active.preview.entry.balances}
            />
          )}
          {active.error && <p role="alert" className="error-line">{active.error}</p>}
          {saveError && <p role="alert" className="error-line">{saveError}</p>}

          <div className="gf-row">
            <button type="button" className="btn btn-primary" disabled={!canSave} onClick={() => void save()}>
              Save
            </button>
            <button type="button" className="btn" onClick={() => setDraft(DEPOSIT_EMPTY)}>Cancel</button>
          </div>
        </>
      )}
    </>
  );
}
