import { useEffect, useMemo, useState } from 'react';

import type { Entry } from '../../shared/EntryChoice';
import { PostingPreview } from '../../shared/PostingPreview';
import { candidateQuery, dollars, errorText, usd, usePreview } from '../../shared/guided/helpers';
import { PostOnce } from '../../shared/guided/PostOnce';
import { getCustomerMoney, previewRefund, saveRefund, type CustomerMoneyOverview, type RefundBody } from './api';

interface RefundDraft {
  customer: string;
  date: string;
  amount: string;
  tax: string;
  bankId: string;
  entry: Entry | null;
}

const REFUND_EMPTY: RefundDraft = { customer: '', date: '', amount: '', tax: '', bankId: '', entry: null };

/** The refund is the whole amount. The tax part can't be more than the refund. */
function refundBody(draft: RefundDraft): RefundBody | null {
  const amount = dollars(draft.amount);
  const tax = draft.tax.trim() === '' ? 0 : dollars(draft.tax);
  if (amount === null || amount <= 0 || tax === null || tax < 0 || tax > amount) return null;
  if (!draft.customer.trim() || !draft.date || !draft.bankId || draft.entry === null) return null;
  if (draft.entry.mode === 'existing' && draft.entry.entryId === '') return null;
  return {
    date: draft.date,
    customer: draft.customer.trim(),
    amount,
    salesTax: tax,
    bankAccountId: draft.bankId,
    entry: draft.entry,
  };
}

/** Refund: Dr 4900 for the refund less its tax, Dr 2260 for the tax part, Cr the bank for the whole refund. */
export function RefundFlow() {
  const [overview, setOverview] = useState<CustomerMoneyOverview | null>(null);
  const [loadError, setLoadError] = useState('');
  const [draft, setDraft] = useState<RefundDraft>(REFUND_EMPTY);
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

  const set = <K extends keyof RefundDraft>(field: K, value: RefundDraft[K]) => setDraft((current) => ({ ...current, [field]: value }));

  const amount = dollars(draft.amount);
  const tax = draft.tax.trim() === '' ? 0 : dollars(draft.tax);
  const taxTooHigh = amount !== null && tax !== null && tax > amount;
  const body = useMemo(() => refundBody(draft), [draft]);
  const { preview, error: previewError, checking } = usePreview(body, previewRefund);
  const canSave = preview !== null && preview.entry.balances && !saving;
  const query = amount !== null && draft.bankId ? candidateQuery(draft.bankId, amount, draft.date) : null;

  const save = async () => {
    if (!body || !canSave) return;
    setSaving(true);
    setSaveError('');
    try {
      await saveRefund(body);
    } catch (error: unknown) {
      setSaveError(errorText(error));
      setSaving(false);
      return;
    }
    const income = Math.round((body.amount - body.salesTax) * 100) / 100;
    setSavedText(`Saved. Income went down by ${usd(income)}.`);
    setDraft(REFUND_EMPTY);
    setSaving(false);
  };

  return (
    <>
      {loadError && <p role="alert" className="error-line">{loadError}</p>}
      {savedText && <p role="status" className="muted">{savedText}</p>}
      {overview === null ? (
        !loadError && <p className="muted">Loading…</p>
      ) : (
        <>
          <h3>I refunded a customer</h3>
          <div className="gf-fields">
            <label className="gf-field">
              Customer
              <input type="text" value={draft.customer} onChange={(e) => set('customer', e.target.value)} />
            </label>
            <label className="gf-field">
              Date paid back
              <input type="date" value={draft.date} onChange={(e) => set('date', e.target.value)} />
            </label>
            <label className="gf-field">
              Refund amount ($)
              <input type="text" inputMode="decimal" value={draft.amount} onChange={(e) => set('amount', e.target.value)} />
            </label>
            <label className="gf-field">
              Sales tax in the refund ($)
              <input
                type="text"
                inputMode="decimal"
                value={draft.tax}
                aria-invalid={taxTooHigh}
                onChange={(e) => set('tax', e.target.value)}
              />
            </label>
            <label className="gf-field">
              Bank account
              <select value={draft.bankId} onChange={(e) => set('bankId', e.target.value)}>
                <option value="">Choose one</option>
                {overview.bankAccounts.map((account) => (
                  <option key={account.accountId} value={account.accountId}>{account.code} {account.name}</option>
                ))}
              </select>
            </label>
          </div>
          {taxTooHigh && <p className="error-line">{"Sales tax can't be more than the refund."}</p>}

          <PostOnce name="refund-entry" value={draft.entry} onChange={(entry) => set('entry', entry)} query={query} />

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
            <button type="button" className="btn" onClick={() => setDraft(REFUND_EMPTY)}>Cancel</button>
          </div>
        </>
      )}
    </>
  );
}
