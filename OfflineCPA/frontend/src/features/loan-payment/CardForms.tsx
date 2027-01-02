import { useEffect, useMemo, useState, type ChangeEvent } from 'react';

import type { Entry } from '../../shared/EntryChoice';
import { PostingPreview } from '../../shared/PostingPreview';
import {
  getCardInterest,
  getCardPayments,
  previewCardInterest,
  previewCardPayment,
  saveCardInterest,
  saveCardPayment,
  type CardInterestBody,
  type CardInterestOverview,
  type CardPaymentBody,
  type CardPaymentOverview,
} from './api';
import { candidateQuery, dollars, errorText, usd, usePreview } from '../../shared/guided/helpers';
import { PostOnce } from '../../shared/guided/PostOnce';

const NO_CARDS = 'No credit card accounts yet. Add one under Accounts first.';

/* ---------- Card payment: the whole amount. Dr card, Cr bank. Never split. ---------- */

interface PaymentDraft {
  cardId: string;
  date: string;
  amount: string;
  bankId: string;
  entry: Entry | null;
}

const PAYMENT_EMPTY: PaymentDraft = { cardId: '', date: '', amount: '', bankId: '', entry: null };

function paymentBody(draft: PaymentDraft): CardPaymentBody | null {
  const amount = dollars(draft.amount);
  if (amount === null || amount <= 0 || !draft.date || !draft.cardId || !draft.bankId || draft.entry === null) return null;
  if (draft.entry.mode === 'existing' && draft.entry.entryId === '') return null;
  return { date: draft.date, amount, cardAccountId: draft.cardId, bankAccountId: draft.bankId, entry: draft.entry };
}

export function CardPaymentForm() {
  const [overview, setOverview] = useState<CardPaymentOverview | null>(null);
  const [loadError, setLoadError] = useState('');
  const [draft, setDraft] = useState<PaymentDraft>(PAYMENT_EMPTY);
  const [saving, setSaving] = useState(false);
  const [saveError, setSaveError] = useState('');
  const [savedText, setSavedText] = useState('');

  useEffect(() => {
    let active = true;
    getCardPayments()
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

  const body = useMemo(() => paymentBody(draft), [draft]);
  const { preview, error: previewError, checking } = usePreview(body, previewCardPayment);
  const canSave = preview !== null && preview.entry.balances && !saving;

  const text = (field: keyof PaymentDraft) => (event: ChangeEvent<HTMLInputElement | HTMLSelectElement>) => {
    const { value } = event.target;
    setDraft((current) => ({ ...current, [field]: value }));
  };

  const save = async () => {
    if (!body || !canSave || !overview) return;
    const card = overview.cardAccounts.find((account) => account.accountId === body.cardAccountId);
    setSaving(true);
    setSaveError('');
    try {
      await saveCardPayment(body);
    } catch (error: unknown) {
      setSaveError(errorText(error));
      setSaving(false);
      return;
    }
    setSavedText(`Payment saved. ${card ? `${card.code} ${card.name}` : 'The card'} paid ${usd(body.amount)}.`);
    setDraft(PAYMENT_EMPTY);
    setSaving(false);
  };

  return (
    <>
      {loadError && <p role="alert" className="error-line">{loadError}</p>}
      {savedText && <p role="status" className="muted">{savedText}</p>}
      {overview === null ? (
        !loadError && <p className="muted">Loading…</p>
      ) : overview.cardAccounts.length === 0 ? (
        <p className="muted">{NO_CARDS}</p>
      ) : (
        <>
          <div className="gf-fields">
            <label className="gf-field">
              Card
              <select value={draft.cardId} onChange={text('cardId')}>
                <option value="">Choose one</option>
                {overview.cardAccounts.map((card) => (
                  <option key={card.accountId} value={card.accountId}>{card.code} {card.name}</option>
                ))}
              </select>
            </label>
            <label className="gf-field">
              Date paid
              <input type="date" value={draft.date} onChange={text('date')} />
            </label>
            <label className="gf-field">
              Amount ($)
              <input type="text" inputMode="decimal" value={draft.amount} onChange={text('amount')} />
            </label>
            <label className="gf-field">
              Bank account
              <select value={draft.bankId} onChange={text('bankId')}>
                <option value="">Choose one</option>
                {overview.bankAccounts.map((account) => (
                  <option key={account.accountId} value={account.accountId}>{account.code} {account.name}</option>
                ))}
              </select>
            </label>
          </div>
          <p className="muted">No interest field. The whole amount goes to the card.</p>

          <PostOnce
            name="card-payment-entry"
            value={draft.entry}
            onChange={(entry) => setDraft((current) => ({ ...current, entry }))}
            query={candidateQuery(draft.bankId, dollars(draft.amount), draft.date)}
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
              Save payment
            </button>
            <button type="button" className="btn" onClick={() => setDraft(PAYMENT_EMPTY)}>Cancel</button>
          </div>
        </>
      )}
    </>
  );
}

/* ---------- Card interest charge: statement date, amount, card. Dr interest, Cr card. ---------- */

interface InterestDraft {
  statementDate: string;
  amount: string;
  cardId: string;
  entry: Entry | null;
}

const INTEREST_EMPTY: InterestDraft = { statementDate: '', amount: '', cardId: '', entry: null };

function interestBody(draft: InterestDraft): CardInterestBody | null {
  const amount = dollars(draft.amount);
  if (amount === null || amount <= 0 || !draft.statementDate || !draft.cardId || draft.entry === null) return null;
  if (draft.entry.mode === 'existing' && draft.entry.entryId === '') return null;
  return { statementDate: draft.statementDate, amount, cardAccountId: draft.cardId, entry: draft.entry };
}

export function CardInterestForm() {
  const [overview, setOverview] = useState<CardInterestOverview | null>(null);
  const [loadError, setLoadError] = useState('');
  const [draft, setDraft] = useState<InterestDraft>(INTEREST_EMPTY);
  const [saving, setSaving] = useState(false);
  const [saveError, setSaveError] = useState('');
  const [savedText, setSavedText] = useState('');

  useEffect(() => {
    let active = true;
    getCardInterest()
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

  const body = useMemo(() => interestBody(draft), [draft]);
  const { preview, error: previewError, checking } = usePreview(body, previewCardInterest);
  const canSave = preview !== null && preview.entry.balances && !saving;

  const text = (field: keyof InterestDraft) => (event: ChangeEvent<HTMLInputElement | HTMLSelectElement>) => {
    const { value } = event.target;
    setDraft((current) => ({ ...current, [field]: value }));
  };

  const save = async () => {
    if (!body || !canSave || !overview) return;
    const card = overview.cardAccounts.find((account) => account.accountId === body.cardAccountId);
    setSaving(true);
    setSaveError('');
    try {
      await saveCardInterest(body);
    } catch (error: unknown) {
      setSaveError(errorText(error));
      setSaving(false);
      return;
    }
    setSavedText(`Interest saved. ${usd(body.amount)} went to interest on ${card ? `${card.code} ${card.name}` : 'the card'}.`);
    setDraft(INTEREST_EMPTY);
    setSaving(false);
  };

  return (
    <>
      {loadError && <p role="alert" className="error-line">{loadError}</p>}
      {savedText && <p role="status" className="muted">{savedText}</p>}
      {overview === null ? (
        !loadError && <p className="muted">Loading…</p>
      ) : overview.cardAccounts.length === 0 ? (
        <p className="muted">{NO_CARDS}</p>
      ) : (
        <>
          <div className="gf-fields">
            <label className="gf-field">
              Statement date
              <input type="date" value={draft.statementDate} onChange={text('statementDate')} />
            </label>
            <label className="gf-field">
              Amount ($)
              <input type="text" inputMode="decimal" value={draft.amount} onChange={text('amount')} />
            </label>
            <label className="gf-field">
              Card
              <select value={draft.cardId} onChange={text('cardId')}>
                <option value="">Choose one</option>
                {overview.cardAccounts.map((card) => (
                  <option key={card.accountId} value={card.accountId}>{card.code} {card.name}</option>
                ))}
              </select>
            </label>
            <label className="gf-field">
              Interest account
              <select value={overview.interestAccountCode} disabled>
                <option value={overview.interestAccountCode}>
                  {overview.interestAccountCode} {overview.interestAccountName}
                </option>
              </select>
            </label>
          </div>

          <PostOnce
            name="card-interest-entry"
            value={draft.entry}
            onChange={(entry) => setDraft((current) => ({ ...current, entry }))}
            query={candidateQuery(draft.cardId, dollars(draft.amount), draft.statementDate)}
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
              Save interest
            </button>
            <button type="button" className="btn" onClick={() => setDraft(INTEREST_EMPTY)}>Cancel</button>
          </div>
        </>
      )}
    </>
  );
}
