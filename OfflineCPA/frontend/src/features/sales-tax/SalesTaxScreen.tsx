import { useEffect, useMemo, useState, type ChangeEvent } from 'react';

import { ApiError } from '../../shared/api';
import { appDate } from '../../shared/dates';
import '../../shared/guided-flow.css';
import { CandidateSelect, type CandidateQuery, type Entry } from '../../shared/EntryChoice';
import { PostingPreview } from '../../shared/PostingPreview';
import { money, parseCents } from '../../shared/splits';

import {
  getSalesTax,
  previewSalesTax,
  saveSalesTax,
  type SalesTaxBody,
  type SalesTaxOverview,
  type SalesTaxPreview,
} from './api';

const errorText = (error: unknown) =>
  error instanceof ApiError ? error.message : 'Something went wrong. Try again.';

const DATE_ERROR_ID = 'sales-tax-date-error';

/** Dollars from "1236.40" or "1,236", or null when it is not a plain amount with at most two decimals. */
const dollars = (raw: string): number | null => {
  const cents = parseCents(raw.replace(/[,\s]/g, ''));
  return cents === null ? null : cents / 100;
};

/** "$1,236.40": money() gives the digits only, so this adds the dollar sign and the commas. */
const usd = (value: number) => {
  const [whole, cents] = money(Math.abs(value)).split('.');
  return `${value < 0 ? '-' : ''}$${whole.replace(/\B(?=(\d{3})+(?!\d))/g, ',')}.${cents}`;
};

interface Draft {
  paidTo: string;
  period: string;
  datePaid: string;
  amount: string;
  paidFromAccountId: string;
  lateFee: string;
  feeAccountId: string;
  entry: Entry | null;
}

const EMPTY_DRAFT: Draft = {
  paidTo: '',
  period: '',
  datePaid: '',
  amount: '',
  paidFromAccountId: '',
  lateFee: '',
  feeAccountId: '',
  entry: null,
};

type TextField = 'paidTo' | 'period' | 'datePaid' | 'amount' | 'paidFromAccountId' | 'lateFee' | 'feeAccountId';

export function SalesTaxScreen() {
  const [overview, setOverview] = useState<SalesTaxOverview | null>(null);
  const [loadError, setLoadError] = useState('');
  const [draft, setDraft] = useState<Draft>(EMPTY_DRAFT);
  const [preview, setPreview] = useState<{ key: string; data: SalesTaxPreview } | null>(null);
  const [previewError, setPreviewError] = useState('');
  const [saving, setSaving] = useState(false);
  const [saveError, setSaveError] = useState('');
  const [saved, setSaved] = useState(false);
  // The date message waits until the user has left the date field or cleared it, never on first load.
  const [dateTouched, setDateTouched] = useState(false);

  useEffect(() => {
    let active = true;
    getSalesTax()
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

  const owed = overview?.owed ?? 0;
  const amount = dollars(draft.amount);
  const lateFee = draft.lateFee.trim() === '' ? 0 : dollars(draft.lateFee);
  const overOwed = amount !== null && amount > owed;

  // The request the preview and Save both send. Null until every field is filled in and the amount is within what is owed.
  const body = useMemo<SalesTaxBody | null>(() => {
    const taxPart = dollars(draft.amount);
    const fee = draft.lateFee.trim() === '' ? 0 : dollars(draft.lateFee);
    if (taxPart === null || taxPart <= 0 || fee === null || taxPart > owed) return null;
    if (!draft.datePaid || !draft.period.trim() || !draft.paidFromAccountId || !draft.entry) return null;
    if (draft.entry.mode === 'existing' && !draft.entry.entryId) return null;
    if (fee > 0 && !draft.feeAccountId) return null;
    return {
      datePaid: draft.datePaid,
      period: draft.period.trim(),
      paidTo: draft.paidTo.trim() || null,
      amount: taxPart,
      lateFee: fee,
      feeAccountId: fee > 0 ? draft.feeAccountId : null,
      paidFromAccountId: draft.paidFromAccountId,
      entry: draft.entry,
    };
  }, [draft, owed]);

  // Nothing posts here. The preview only reads what Save would post.
  useEffect(() => {
    let active = true;
    setPreview(null);
    setPreviewError('');
    if (body) {
      previewSalesTax(body)
        .then((data) => {
          if (active) setPreview({ key: JSON.stringify(body), data });
        })
        .catch((error: unknown) => {
          if (active) setPreviewError(errorText(error));
        });
    }
    return () => {
      active = false;
    };
  }, [body]);

  const key = body ? JSON.stringify(body) : '';
  const previewFresh = body !== null && preview !== null && preview.key === key;
  const canSave = previewFresh && preview.data.entry.balances && !saving;

  const text = (field: TextField) => (event: ChangeEvent<HTMLInputElement | HTMLSelectElement>) => {
    const { value } = event.target;
    setDraft((current) => ({ ...current, [field]: value }));
  };

  const dateError = dateTouched && !draft.datePaid;
  const dateChange = (event: ChangeEvent<HTMLInputElement>) => {
    if (!event.target.value) setDateTouched(true);
    text('datePaid')(event);
  };

  const save = async () => {
    if (!body || !canSave) return;
    setSaving(true);
    setSaveError('');
    try {
      await saveSalesTax(body);
    } catch (error: unknown) {
      setSaveError(errorText(error));
      setSaving(false);
      return;
    }
    setDraft(EMPTY_DRAFT);
    setDateTouched(false);
    setSaved(true);
    try {
      setOverview(await getSalesTax());
    } catch (error: unknown) {
      setLoadError(errorText(error));
    }
    setSaving(false);
  };

  const cancel = () => {
    setDraft(EMPTY_DRAFT);
    setDateTouched(false);
    setSaveError('');
    setSaved(false);
  };

  // The bank line to match: money leaving the bank is negative, and it includes any late fee.
  const candidateQuery: CandidateQuery | null =
    draft.paidFromAccountId && amount !== null && amount > 0 && lateFee !== null && draft.datePaid
      ? { accountId: draft.paidFromAccountId, amount: -(amount + lateFee), date: draft.datePaid }
      : null;

  return (
    <section className="guided" aria-labelledby="sales-tax-h">
      <h2 id="sales-tax-h">Pay sales tax to the state</h2>
      <p className="muted">Records the sales tax you send to the state, so the amount you owe goes down.</p>
      {loadError && <p role="alert" className="error-line">{loadError}</p>}
      {overview === null && !loadError && <p className="muted">Loading…</p>}
      {overview && (
        <>
          <div className="gf-stats">
            <div className="gf-stat">
              <span>Sales tax collected, not yet paid</span>
              <strong>{usd(overview.owed)}</strong>
            </div>
            <div className="gf-stat">
              <span>Last payment</span>
              <strong>{overview.lastPaid ? appDate(overview.lastPaid) : 'None yet'}</strong>
            </div>
          </div>

          {saved && <p role="status" className="muted">Payment saved. Sales tax owed: {usd(overview.owed)}.</p>}

          {overview.owed === 0 ? (
            !saved && <p className="muted">No sales tax collected yet. Sales tax shows here once a sale records it.</p>
          ) : (
            <>
              <div className="gf-fields">
                <label className="gf-field">
                  Paid to
                  <input type="text" value={draft.paidTo} onChange={text('paidTo')} />
                </label>
                <label className="gf-field">
                  Period it covers
                  <input type="text" value={draft.period} onChange={text('period')} />
                </label>
                <div>
                  <label className="gf-field">
                    Date paid
                    <input
                      type="date"
                      value={draft.datePaid}
                      onChange={dateChange}
                      onBlur={() => setDateTouched(true)}
                      aria-invalid={dateError ? true : undefined}
                      aria-describedby={dateError ? DATE_ERROR_ID : undefined}
                    />
                  </label>
                  {dateError && (
                    <p id={DATE_ERROR_ID} role="alert" className="error-line">
                      Choose the date you paid.
                    </p>
                  )}
                </div>
                <label className="gf-field">
                  Amount ($)
                  <input type="text" inputMode="decimal" value={draft.amount} onChange={text('amount')} aria-invalid={overOwed} />
                </label>
                <label className="gf-field">
                  Paid from
                  <select value={draft.paidFromAccountId} onChange={text('paidFromAccountId')}>
                    <option value="">Choose one</option>
                    {overview.bankAccounts.map((account) => (
                      <option key={account.accountId} value={account.accountId}>
                        {account.code} {account.name}
                      </option>
                    ))}
                  </select>
                </label>
              </div>
              {overOwed && (
                <p role="alert" className="error-line">
                  This is more than the {usd(owed)} you owe. Enter the tax part only, and put any late fee below.
                </p>
              )}

              <fieldset className="gf-entry">
                <legend>Money posts once. How should this one be recorded?</legend>
                <label className="gf-check">
                  <input
                    type="radio"
                    name="sales-tax-entry"
                    checked={draft.entry?.mode === 'new'}
                    onChange={() => setDraft((current) => ({ ...current, entry: { mode: 'new' } }))}
                  />
                  Post new entry
                </label>
                <label className="gf-check">
                  <input
                    type="radio"
                    name="sales-tax-entry"
                    checked={draft.entry?.mode === 'existing'}
                    onChange={() => setDraft((current) => ({ ...current, entry: { mode: 'existing', entryId: '' } }))}
                  />
                  Use the bank line already imported
                </label>
                {draft.entry?.mode === 'existing' && (
                  <CandidateSelect
                    query={candidateQuery}
                    value={draft.entry.entryId}
                    onChange={(entryId) => setDraft((current) => ({ ...current, entry: { mode: 'existing', entryId } }))}
                    listPath="/guided/sales-tax/matches"
                    label="Bank line already in books (same amount, within 3 days)"
                  />
                )}
              </fieldset>

              <details>
                <summary>Part of the payment was a late fee or interest</summary>
                <div className="gf-fields">
                  <label className="gf-field">
                    Late fee or interest ($)
                    <input type="text" inputMode="decimal" value={draft.lateFee} onChange={text('lateFee')} />
                  </label>
                  <label className="gf-field">
                    Post it to
                    <select value={draft.feeAccountId} onChange={text('feeAccountId')}>
                      <option value="">Choose one</option>
                      {overview.expenseAccounts.map((account) => (
                        <option key={account.accountId} value={account.accountId}>
                          {account.code} {account.name}
                        </option>
                      ))}
                    </select>
                  </label>
                </div>
                <p className="muted">That part posts to the account you choose. Only the tax part lowers Sales Tax Payable.</p>
              </details>

              {body && !preview && !previewError && <p className="muted">Checking the entry…</p>}
              {previewFresh && (
                <>
                  <PostingPreview
                    lines={preview.data.entry.lines}
                    debit={preview.data.entry.debit}
                    credit={preview.data.entry.credit}
                    balances={preview.data.entry.balances}
                  />
                  <p className="muted">
                    This lowers what you owe by {usd(amount ?? 0)} and adds no expense. The tax was never your income.
                  </p>
                </>
              )}
              {previewError && <p role="alert" className="error-line">{previewError}</p>}
              {saveError && <p role="alert" className="error-line">{saveError}</p>}

              <div className="gf-row">
                <button type="button" className="btn btn-primary" disabled={!canSave} onClick={() => void save()}>
                  Save payment
                </button>
                <button type="button" className="btn" onClick={cancel}>Cancel</button>
              </div>
            </>
          )}
        </>
      )}
    </section>
  );
}
