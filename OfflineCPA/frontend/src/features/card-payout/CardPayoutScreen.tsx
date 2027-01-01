import { useEffect, useMemo, useState, type ChangeEvent } from 'react';

import { ApiError } from '../../shared/api';
import { appDate } from '../../shared/dates';
import type { Entry } from '../../shared/EntryChoice';
import '../../shared/guided-flow.css';
import { PostingPreview } from '../../shared/PostingPreview';
import { money, parseCents } from '../../shared/splits';

import {
  getCardPayouts,
  previewCardPayout,
  saveCardPayout,
  type CardPayoutBody,
  type CardPayoutOverview,
  type CardPayoutPreview,
  type CardPayoutRow,
} from './api';

const errorText = (error: unknown) =>
  error instanceof ApiError ? error.message : 'Something went wrong. Try again.';

/** Dollars from "1800.00" or "1,800", or null when it is not a plain amount with at most two decimals. */
const dollars = (raw: string): number | null => {
  const cents = parseCents(raw.replace(/[,\s]/g, ''));
  return cents === null ? null : cents / 100;
};

/** "$1,842.15": money() gives the digits only, so this adds the dollar sign and the commas. */
const usd = (value: number) => {
  const [whole, cents] = money(Math.abs(value)).split('.');
  return `${value < 0 ? '-' : ''}$${whole.replace(/\B(?=(\d{3})+(?!\d))/g, ',')}.${cents}`;
};

const toCents = (dollarsValue: number) => Math.round(dollarsValue * 100);

interface Draft {
  grossSales: string;
  salesTax: string;
  processorFee: string;
  rowId: string;
  newDate: string;
  newBankId: string;
  entry: Entry | null;
}

const EMPTY_DRAFT: Draft = {
  grossSales: '',
  salesTax: '',
  processorFee: '',
  rowId: '',
  newDate: '',
  newBankId: '',
  entry: null,
};

/** The checks the screen makes before it asks the server for a preview. Amounts are whole cents so the sum is exact. */
interface Plan {
  body: CardPayoutBody | null;
  partsCents: number | null;
  bankCents: number | null;
  mismatch: string | null;
  picked: CardPayoutRow | null;
}

const planFor = (draft: Draft, overview: CardPayoutOverview): Plan => {
  const gross = dollars(draft.grossSales);
  const tax = draft.salesTax.trim() === '' ? 0 : dollars(draft.salesTax);
  const fee = draft.processorFee.trim() === '' ? 0 : dollars(draft.processorFee);
  const picked = overview.payouts.find((row) => row.rowId === draft.rowId) ?? null;
  const partsCents = gross !== null && tax !== null && fee !== null ? toCents(gross) + toCents(tax) - toCents(fee) : null;
  const existing = draft.entry?.mode === 'existing';
  const bankCents = existing ? (picked ? toCents(picked.amount) : null) : partsCents;

  let mismatch: string | null = null;
  if (existing && picked && partsCents !== null && partsCents !== bankCents) {
    const apart = Math.abs(partsCents - toCents(picked.amount)) / 100;
    mismatch = `The parts add up to ${usd(partsCents / 100)}, but the bank line is ${usd(picked.amount)}. They are ${usd(apart)} apart.`;
  }

  const salesAccount = overview.salesAccounts.find((account) => account.code === '4000') ?? overview.salesAccounts[0];
  const bankAccountId = existing ? picked?.bankAccountId : draft.newBankId;
  const date = existing ? picked?.date : draft.newDate;
  const ready =
    gross !== null && gross > 0 && tax !== null && fee !== null && partsCents !== null && partsCents > 0 &&
    draft.entry !== null && salesAccount !== undefined && !!bankAccountId && !!date && mismatch === null &&
    (!existing || (!!draft.entry?.mode && draft.entry.mode === 'existing' && draft.entry.entryId !== '' && picked !== null));

  const body: CardPayoutBody | null = ready && gross !== null && tax !== null && fee !== null && draft.entry && salesAccount && bankAccountId && date
    ? {
        date,
        bankAmount: (bankCents ?? 0) / 100,
        grossSales: gross,
        processorFee: fee,
        salesTax: tax,
        salesAccountId: salesAccount.accountId,
        bankAccountId,
        entry: draft.entry,
      }
    : null;
  return { body, partsCents, bankCents, mismatch, picked };
};

export function CardPayoutScreen() {
  const [overview, setOverview] = useState<CardPayoutOverview | null>(null);
  const [loadError, setLoadError] = useState('');
  const [draft, setDraft] = useState<Draft>(EMPTY_DRAFT);
  const [preview, setPreview] = useState<{ key: string; data: CardPayoutPreview } | null>(null);
  const [previewError, setPreviewError] = useState('');
  const [saving, setSaving] = useState(false);
  const [saveError, setSaveError] = useState('');
  const [savedText, setSavedText] = useState('');

  useEffect(() => {
    let active = true;
    getCardPayouts()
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

  const plan = useMemo<Plan | null>(() => (overview ? planFor(draft, overview) : null), [draft, overview]);
  const body = plan?.body ?? null;

  // Nothing posts here. The preview only reads what Save would post.
  useEffect(() => {
    let active = true;
    setPreview(null);
    setPreviewError('');
    if (body) {
      previewCardPayout(body)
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

  const text = (field: keyof Draft) => (event: ChangeEvent<HTMLInputElement | HTMLSelectElement>) => {
    const { value } = event.target;
    setDraft((current) => ({ ...current, [field]: value }));
  };

  const save = async () => {
    if (!body || !canSave || !overview) return;
    setSaving(true);
    setSaveError('');
    try {
      await saveCardPayout(body);
    } catch (error: unknown) {
      setSaveError(errorText(error));
      setSaving(false);
      return;
    }
    setSavedText(`Split saved. Card sales ${usd(body.grossSales)}, fee ${usd(body.processorFee)}, sales tax ${usd(body.salesTax)}.`);
    setDraft(EMPTY_DRAFT);
    try {
      setOverview(await getCardPayouts());
    } catch (error: unknown) {
      setLoadError(errorText(error));
    }
    setSaving(false);
  };

  const cancel = () => {
    setDraft(EMPTY_DRAFT);
    setSaveError('');
    setSavedText('');
  };

  const bankLabel = (row: CardPayoutRow) => {
    const account = overview?.bankAccounts.find((bank) => bank.accountId === row.bankAccountId);
    return account ? `${account.code} ${account.name}` : row.bankCode;
  };

  const existing = draft.entry?.mode === 'existing';
  const feeInvalid = plan?.mismatch != null;
  // Same rule the server applies to an existing bank line: the same amount as the split's bank side. The
  // 3-day window (ExpenseMatcher.DateWindowDays) is checked by the server against the split's own date,
  // which on this path is the bank line's date, so the amount is the rule that narrows the list here.
  // A line already chosen stays listed, so a later fee edit can show the mismatch sentence against it.
  const sameAmount = overview && plan?.partsCents != null
    ? overview.payouts.filter((row) => toCents(row.amount) === plan.partsCents || row.rowId === draft.rowId)
    : [];

  return (
    <section className="guided card-payout" aria-labelledby="card-payout-h">
      <h2 id="card-payout-h">Split a card payout</h2>
      <p className="muted">Turns one net payout from your card processor into sales, the processor fee and sales tax.</p>
      {loadError && <p role="alert" className="error-line">{loadError}</p>}
      {overview === null && !loadError && <p className="muted">Loading…</p>}
      {savedText && <p role="status" className="muted">{savedText}</p>}
      {overview && (
        <>
          <div className="gf-stats">
            <div className="gf-stat">
              <span>Sales + tax - fee</span>
              <strong>{plan?.partsCents != null ? usd(plan.partsCents / 100) : '—'}</strong>
            </div>
            <div className="gf-stat">
              <span>Bank line</span>
              <strong>{plan?.bankCents != null ? usd(plan.bankCents / 100) : '—'}</strong>
            </div>
            <div className="gf-stat">
              <span>Difference</span>
              <strong>
                {plan?.partsCents != null && plan.bankCents != null ? usd((plan.bankCents - plan.partsCents) / 100) : '—'}
              </strong>
            </div>
          </div>

          {overview.payouts.length === 0 ? (
            !savedText && (
              <p className="muted">No card payouts in the bank lines yet. Import a bank statement to split a payout.</p>
            )
          ) : (
            <>
              <div className="gf-fields">
                <label className="gf-field">
                  Card sales before fees ($)
                  <input type="text" inputMode="decimal" value={draft.grossSales} onChange={text('grossSales')} />
                </label>
                <label className="gf-field">
                  Sales tax collected ($)
                  <input type="text" inputMode="decimal" value={draft.salesTax} onChange={text('salesTax')} />
                </label>
                <div>
                  <label className="gf-field">
                    Processor fee ($)
                    <input
                      type="text"
                      inputMode="decimal"
                      value={draft.processorFee}
                      onChange={text('processorFee')}
                      aria-invalid={feeInvalid ? true : undefined}
                      aria-describedby={feeInvalid ? 'card-payout-fee-error' : undefined}
                    />
                  </label>
                  {feeInvalid && (
                    <p id="card-payout-fee-error" role="alert" className="error-line">{plan?.mismatch}</p>
                  )}
                </div>
                <label className="gf-field">
                  Fee account
                  <select value={overview.feeAccountCode} disabled>
                    <option value={overview.feeAccountCode}>
                      {overview.feeAccountCode} {overview.feeAccountName}
                    </option>
                  </select>
                </label>
              </div>

              <fieldset className="gf-entry">
                <legend>Money posts once. How should this one be recorded?</legend>
                <label className="gf-check">
                  <input
                    type="radio"
                    name="card-payout-entry"
                    checked={draft.entry?.mode === 'new'}
                    onChange={() => setDraft((current) => ({ ...current, entry: { mode: 'new' } }))}
                  />
                  Post new entry
                </label>
                <label className="gf-check">
                  <input
                    type="radio"
                    name="card-payout-entry"
                    checked={existing}
                    onChange={() => setDraft((current) => ({ ...current, entry: { mode: 'existing', entryId: '' } }))}
                  />
                  Use the bank line already imported
                </label>
                {existing && (
                  <label className="gf-field">
                    Bank line already in books (same amount, within 3 days)
                    <select
                      value={draft.rowId}
                      onChange={(event) => {
                        const rowId = event.target.value;
                        setDraft((current) => ({ ...current, rowId, entry: { mode: 'existing', entryId: rowId } }));
                      }}
                    >
                      <option value="">Choose one</option>
                      {sameAmount.map((row) => (
                        <option key={row.rowId} value={row.rowId}>
                          {appDate(row.date)}, {bankLabel(row)}, {row.description}, {usd(row.amount)}
                        </option>
                      ))}
                    </select>
                  </label>
                )}
                {draft.entry?.mode === 'new' && (
                  <div className="gf-fields">
                    <label className="gf-field">
                      Deposit date
                      <input type="date" value={draft.newDate} onChange={text('newDate')} />
                    </label>
                    <label className="gf-field">
                      Paid into
                      <select value={draft.newBankId} onChange={text('newBankId')}>
                        <option value="">Choose one</option>
                        {overview.bankAccounts.map((account) => (
                          <option key={account.accountId} value={account.accountId}>
                            {account.code} {account.name}
                          </option>
                        ))}
                      </select>
                    </label>
                  </div>
                )}
              </fieldset>

              {body && !preview && !previewError && <p className="muted">Checking the entry…</p>}
              {previewFresh && (
                <>
                  <PostingPreview
                    lines={preview.data.entry.lines}
                    debit={preview.data.entry.debit}
                    credit={preview.data.entry.credit}
                    balances={preview.data.entry.balances}
                  />
                </>
              )}
              {previewError && <p role="alert" className="error-line">{previewError}</p>}
              {saveError && <p role="alert" className="error-line">{saveError}</p>}

              <div className="gf-row">
                <button type="button" className="btn btn-primary" disabled={!canSave} onClick={() => void save()}>
                  Save split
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
