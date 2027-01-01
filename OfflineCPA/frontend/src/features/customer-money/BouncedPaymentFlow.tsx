import { useEffect, useMemo, useState } from 'react';

import type { Entry } from '../../shared/EntryChoice';
import { appDate } from '../../shared/dates';
import { PostingPreview } from '../../shared/PostingPreview';
import { candidateQuery, dollars, errorText, usd, usePreview } from '../../shared/guided/helpers';
import { PostOnce } from '../../shared/guided/PostOnce';
import {
  getCustomerMoney,
  previewBouncedPayment,
  saveBouncedPayment,
  type BounceCandidate,
  type BouncedPaymentBody,
  type CustomerMoneyOverview,
  type FlowAccount,
} from './api';

/**
 * The overview does not say whether the books belong to a sole proprietor (6300) or an S corporation (6200),
 * so the default is the first expense account named like "Commissions" or "Other Deductions". The user can change it.
 */
export function defaultFeeAccountId(expenses: FlowAccount[]): string {
  return expenses.find((account) => /commissions|other deductions/i.test(account.name))?.accountId ?? '';
}

interface BounceDraft {
  customer: string;
  date: string;
  originalId: string;
  purpose: '' | 'invoice' | 'sale';
  salesId: string;
  fee: string;
  feeId: string;
  entry: Entry | null;
}

const BOUNCE_EMPTY: BounceDraft = { customer: '', date: '', originalId: '', purpose: '', salesId: '', fee: '', feeId: '', entry: null };

/** A held deposit always goes back to 2500 with no income account. Any other payment needs the invoice-or-sale choice. */
function bouncedBody(
  draft: BounceDraft,
  original: BounceCandidate | undefined,
  feeAccountId: string,
  fee: number | null,
): BouncedPaymentBody | null {
  if (!original || fee === null || fee < 0 || !draft.date || !draft.customer.trim() || draft.entry === null) return null;
  if (draft.entry.mode === 'existing' && draft.entry.entryId === '') return null;
  if (fee > 0 && !feeAccountId) return null;
  let salesAccountId: string | null = null;
  if (!original.held) {
    if (draft.purpose === 'invoice') salesAccountId = null;
    else if (draft.purpose === 'sale' && draft.salesId) salesAccountId = draft.salesId;
    else return null;
  }
  return {
    date: draft.date,
    customer: draft.customer.trim(),
    amount: original.amount,
    bankFee: fee,
    salesAccountId,
    feeAccountId: fee > 0 ? feeAccountId : null,
    bankAccountId: original.bankAccount.accountId,
    originalEntryId: original.entryId,
    entry: draft.entry,
  };
}

/** Bounced payment: the bank took back a deposit. The amount and bank account come from the deposit picked. */
export function BouncedPaymentFlow() {
  const [overview, setOverview] = useState<CustomerMoneyOverview | null>(null);
  const [loadError, setLoadError] = useState('');
  const [draft, setDraft] = useState<BounceDraft>(BOUNCE_EMPTY);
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

  const set = <K extends keyof BounceDraft>(field: K, value: BounceDraft[K]) => setDraft((current) => ({ ...current, [field]: value }));

  const original = overview?.bounceCandidates.find((candidate) => candidate.entryId === draft.originalId);
  const fee = draft.fee.trim() === '' ? 0 : dollars(draft.fee);
  const feeAccountId = draft.feeId || defaultFeeAccountId(overview?.expenseAccounts ?? []);
  const body = useMemo(() => bouncedBody(draft, original, feeAccountId, fee), [draft, original, feeAccountId, fee]);
  const { preview, error: previewError, checking } = usePreview(body, previewBouncedPayment);
  const canSave = preview !== null && preview.entry.balances && !saving;

  // The bank line to look for is the money out: the deposit plus the fee.
  const total = original && fee !== null ? Math.round((original.amount + fee) * 100) / 100 : null;
  const query = original && total !== null ? candidateQuery(original.bankAccount.accountId, total, draft.date) : null;

  const save = async () => {
    if (!body || !canSave) return;
    setSaving(true);
    setSaveError('');
    try {
      await saveBouncedPayment(body);
    } catch (error: unknown) {
      setSaveError(errorText(error));
      setSaving(false);
      return;
    }
    setSavedText(`Saved. ${usd(body.amount)} is back on the books for ${body.customer}.`);
    setDraft(BOUNCE_EMPTY);
    setSaving(false);
    // The deposit that bounced leaves the list, so read the overview again.
    getCustomerMoney()
      .then(setOverview)
      .catch((error: unknown) => setLoadError(errorText(error)));
  };

  return (
    <>
      {loadError && <p role="alert" className="error-line">{loadError}</p>}
      {savedText && <p role="status" className="muted">{savedText}</p>}
      {overview === null ? (
        !loadError && <p className="muted">Loading…</p>
      ) : overview.bounceCandidates.length === 0 ? (
        <p className="muted">No deposit on a bank or card account is waiting to bounce. Import the bank statement first.</p>
      ) : (
        <>
          <h3>A customer payment bounced</h3>
          <div className="gf-fields">
            <label className="gf-field">
              Customer
              <input type="text" value={draft.customer} onChange={(e) => set('customer', e.target.value)} />
            </label>
            <label className="gf-field">
              Original deposit
              <select value={draft.originalId} onChange={(e) => set('originalId', e.target.value)}>
                <option value="">Choose one</option>
                {overview.bounceCandidates.map((candidate) => (
                  <option key={candidate.entryId} value={candidate.entryId}>
                    {appDate(candidate.date)}, {usd(candidate.amount)}{candidate.held ? ' (held)' : ''}
                  </option>
                ))}
              </select>
            </label>
            {original && !original.held && (
              <>
                <label className="gf-field">
                  What did it pay for?
                  <select value={draft.purpose} onChange={(e) => set('purpose', e.target.value as BounceDraft['purpose'])}>
                    <option value="">Choose one</option>
                    <option value="invoice">An invoice they still owe</option>
                    <option value="sale">A sale I recorded as income</option>
                  </select>
                </label>
                {draft.purpose === 'sale' && (
                  <label className="gf-field">
                    Income account
                    <select value={draft.salesId} onChange={(e) => set('salesId', e.target.value)}>
                      <option value="">Choose one</option>
                      {overview.incomeAccounts.map((account) => (
                        <option key={account.accountId} value={account.accountId}>{account.code} {account.name}</option>
                      ))}
                    </select>
                  </label>
                )}
              </>
            )}
            <label className="gf-field">
              Date the bank returned it
              <input type="date" value={draft.date} onChange={(e) => set('date', e.target.value)} />
            </label>
            <label className="gf-field">
              Bank fee charged ($)
              <input type="text" inputMode="decimal" value={draft.fee} onChange={(e) => set('fee', e.target.value)} />
            </label>
            <label className="gf-field">
              Fee account
              <select value={feeAccountId} onChange={(e) => set('feeId', e.target.value)}>
                <option value="">Choose one</option>
                {overview.expenseAccounts.map((account) => (
                  <option key={account.accountId} value={account.accountId}>{account.code} {account.name}</option>
                ))}
              </select>
            </label>
          </div>
          {original && (
            <p className="muted">
              {usd(original.amount)} from {original.bankAccount.code} {original.bankAccount.name}.
              {original.held && ' It was still held in 2500 Customer Deposits. It goes back there; no income or receivable changes.'}
            </p>
          )}
          {!original && draft.customer.trim() !== '' && <p className="error-line">Choose the deposit that bounced.</p>}

          <PostOnce
            name="bounced-entry"
            value={draft.entry}
            onChange={(entry) => set('entry', entry)}
            query={query}
          />

          {body !== null && checking && <p className="muted">Checking the entry…</p>}
          {preview !== null && (
            <PostingPreview
              lines={preview.entry.lines}
              debit={preview.entry.debit}
              credit={preview.entry.credit}
              balances={preview.entry.balances}
            />
          )}
          {previewError && <p role="alert" className="error-line">{previewError}</p>}
          {saveError && <p role="alert" className="error-line">{saveError}</p>}

          <div className="gf-row">
            <button type="button" className="btn btn-primary" disabled={!canSave} onClick={() => void save()}>
              Save
            </button>
            <button type="button" className="btn" onClick={() => setDraft(BOUNCE_EMPTY)}>Cancel</button>
          </div>
        </>
      )}
    </>
  );
}
