import { useEffect, useMemo, useState, type ChangeEvent } from 'react';

import type { Entry } from '../../shared/EntryChoice';
import { PostingPreview } from '../../shared/PostingPreview';
import {
  getLoanPayments,
  previewLoanPayment,
  saveLoanPayment,
  type LoanBorrowing,
  type LoanPaymentBody,
  type LoanPaymentOverview,
} from './api';
import { candidateQuery, dollars, errorText, usd, usePreview } from '../../shared/guided/helpers';
import { PostOnce } from '../../shared/guided/PostOnce';

const NEW_LOAN = 'new';

interface Draft {
  /** '' until a choice is made, NEW_LOAN for a loan not in the books yet, or a loan's accountId. */
  loanId: string;
  newLoanName: string;
  /** New loan only: the balance before this payment, from the lender's statement. */
  balance: string;
  /** New loan only: when it was borrowed. '' until a choice is made. */
  borrowing: '' | LoanBorrowing;
  /** Money borrowed this year only: the day it was borrowed. */
  borrowedOn: string;
  borrowEntry: Entry | null;
  borrowAssetId: string;
  date: string;
  payment: string;
  interest: string;
  interestCode: string;
  bankId: string;
  entry: Entry | null;
}

const EMPTY: Draft = {
  loanId: '',
  newLoanName: '',
  balance: '',
  borrowing: '',
  borrowedOn: '',
  borrowEntry: null,
  borrowAssetId: '',
  date: '',
  payment: '',
  interest: '',
  interestCode: '',
  bankId: '',
  entry: null,
};

/** The Save body, or null until every field is filled in and the interest fits inside the payment. */
function bodyFor(draft: Draft, overview: LoanPaymentOverview): LoanPaymentBody | null {
  const payment = dollars(draft.payment);
  const interest = draft.interest.trim() === '' ? 0 : dollars(draft.interest);
  if (payment === null || interest === null || payment <= 0 || interest < 0 || interest > payment) return null;
  if (!draft.date || !draft.bankId || draft.entry === null) return null;
  if (draft.entry.mode === 'existing' && draft.entry.entryId === '') return null;

  const isNew = draft.loanId === NEW_LOAN;
  const newName = draft.newLoanName.trim();
  if (isNew ? newName === '' : !overview.loanAccounts.some((loan) => loan.accountId === draft.loanId)) return null;

  const balance = isNew ? dollars(draft.balance) : null;
  const borrowing = isNew && draft.borrowing !== '' ? draft.borrowing : null;
  const thisYear = borrowing === 'bank' || borrowing === 'asset';
  if (isNew) {
    if (balance === null || balance <= 0 || borrowing === null) return null;
    if (thisYear && draft.borrowedOn === '') return null;
    if (borrowing === 'bank' && (draft.borrowEntry === null || (draft.borrowEntry.mode === 'existing' && draft.borrowEntry.entryId === ''))) {
      return null;
    }
    if (borrowing === 'asset' && draft.borrowAssetId === '') return null;
  }

  return {
    date: draft.date,
    paymentAmount: payment,
    interestAmount: interest,
    loanAccountId: isNew ? null : draft.loanId,
    newLoanName: isNew ? newName : null,
    bankAccountId: draft.bankId,
    interestAccountCode: draft.interestCode || overview.interestAccountCode,
    entry: draft.entry,
    startingBalance: balance,
    borrowing,
    borrowEntry: borrowing === 'bank' ? draft.borrowEntry : null,
    borrowAssetId: borrowing === 'asset' ? draft.borrowAssetId : null,
    borrowedOn: thisYear ? draft.borrowedOn : null,
  };
}

/** Loan payment: split into principal and interest. Dr loan for the principal, Dr interest, Cr bank for the whole payment. */
export function LoanForm() {
  const [overview, setOverview] = useState<LoanPaymentOverview | null>(null);
  const [loadError, setLoadError] = useState('');
  const [draft, setDraft] = useState<Draft>(EMPTY);
  const [saving, setSaving] = useState(false);
  const [saveError, setSaveError] = useState('');
  const [savedText, setSavedText] = useState('');

  useEffect(() => {
    let active = true;
    getLoanPayments()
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

  const body = useMemo(() => (overview ? bodyFor(draft, overview) : null), [draft, overview]);
  const { preview, error: previewError, checking } = usePreview(body, previewLoanPayment);

  const payment = dollars(draft.payment);
  const interest = draft.interest.trim() === '' ? 0 : dollars(draft.interest);
  const picked = overview?.loanAccounts.find((loan) => loan.accountId === draft.loanId) ?? null;
  const isNew = draft.loanId === NEW_LOAN;
  const principalCents =
    payment !== null && interest !== null && interest <= payment ? Math.round(payment * 100) - Math.round(interest * 100) : null;
  const principal = principalCents === null ? null : principalCents / 100;
  const after = picked !== null && principalCents !== null ? (Math.round(picked.balance * 100) - principalCents) / 100 : null;
  const interestError =
    payment !== null && interest !== null && interest > payment
      ? `Interest can't be more than the ${usd(payment)} payment.`
      : null;

  const canSave = preview !== null && preview.entry.balances && (preview.borrowing === null || preview.borrowing.balances) && !saving;

  const text = (field: keyof Draft) => (event: ChangeEvent<HTMLInputElement | HTMLSelectElement>) => {
    const { value } = event.target;
    setDraft((current) => ({ ...current, [field]: value }));
  };

  const save = async () => {
    if (!body || !canSave) return;
    setSaving(true);
    setSaveError('');
    try {
      await saveLoanPayment(body);
    } catch (error: unknown) {
      setSaveError(errorText(error));
      setSaving(false);
      return;
    }
    setSavedText(
      after !== null && picked !== null
        ? `Split saved. Loan balance: ${usd(after)}.`
        : 'Split saved. The new loan is in your books.',
    );
    setDraft(EMPTY);
    try {
      setOverview(await getLoanPayments());
    } catch (error: unknown) {
      setLoadError(errorText(error));
    }
    setSaving(false);
  };

  const cancel = () => {
    setDraft(EMPTY);
    setSaveError('');
    setSavedText('');
  };

  return (
    <>
      {loadError && <p role="alert" className="error-line">{loadError}</p>}
      {savedText && <p role="status" className="muted">{savedText}</p>}
      {overview === null ? (
        !loadError && <p className="muted">Loading…</p>
      ) : (
        <>
          {overview.loanAccounts.length === 0 && (
            <p className="muted">No loan accounts yet. Name a new loan to record this payment.</p>
          )}
          <div className="gf-fields">
            <label className="gf-field">
              Loan
              <select value={draft.loanId} onChange={text('loanId')}>
                <option value="">Choose one</option>
                {overview.loanAccounts.map((loan) => (
                  <option key={loan.accountId} value={loan.accountId}>
                    {loan.code} {loan.name}
                  </option>
                ))}
                <option value={NEW_LOAN}>New loan</option>
              </select>
            </label>
            {isNew && (
              <label className="gf-field">
                New loan name
                <input type="text" value={draft.newLoanName} onChange={text('newLoanName')} />
              </label>
            )}
            <label className="gf-field">
              Date paid
              <input type="date" value={draft.date} onChange={text('date')} />
            </label>
            <label className="gf-field">
              Payment ($)
              <input type="text" inputMode="decimal" value={draft.payment} onChange={text('payment')} />
            </label>
            <div>
              <label className="gf-field">
                Interest, from the lender&apos;s statement ($)
                <input
                  type="text"
                  inputMode="decimal"
                  value={draft.interest}
                  onChange={text('interest')}
                  aria-invalid={interestError !== null ? true : undefined}
                  aria-describedby={interestError !== null ? 'loan-interest-error' : undefined}
                />
              </label>
              {interestError !== null && <p id="loan-interest-error" role="alert" className="error-line">{interestError}</p>}
            </div>
            <label className="gf-field">
              Interest account
              <select value={draft.interestCode || overview.interestAccountCode} onChange={text('interestCode')}>
                {overview.interestAccounts.map((account) => (
                  <option key={account.code} value={account.code}>
                    {account.code} {account.name}
                  </option>
                ))}
              </select>
            </label>
            <label className="gf-field">
              Bank account
              <select value={draft.bankId} onChange={text('bankId')}>
                <option value="">Choose one</option>
                {overview.bankAccounts.map((account) => (
                  <option key={account.accountId} value={account.accountId}>
                    {account.code} {account.name}
                  </option>
                ))}
              </select>
            </label>
          </div>

          {isNew && (
            <div className="gf-new-loan">
              <p className="muted">A new loan account needs its balance first, or it would show a minus balance. Nothing posts until you press Save.</p>
              <label className="gf-field">
                Balance before this payment, from your lender&apos;s statement ($)
                <input type="text" inputMode="decimal" value={draft.balance} onChange={text('balance')} />
              </label>
              <fieldset className="gf-entry">
                <legend>When did you borrow it?</legend>
                <label className="gf-check">
                  <input
                    type="radio"
                    name="loan-borrowing"
                    checked={draft.borrowing === 'before'}
                    onChange={() => setDraft((current) => ({ ...current, borrowing: 'before' }))}
                  />
                  Before these books started
                </label>
                <label className="gf-check">
                  <input
                    type="radio"
                    name="loan-borrowing"
                    checked={draft.borrowing === 'bank'}
                    onChange={() => setDraft((current) => ({ ...current, borrowing: 'bank' }))}
                  />
                  This year, and the money came into a bank account
                </label>
                <label className="gf-check">
                  <input
                    type="radio"
                    name="loan-borrowing"
                    checked={draft.borrowing === 'asset'}
                    onChange={() => setDraft((current) => ({ ...current, borrowing: 'asset' }))}
                  />
                  This year, and it paid for something (like equipment)
                </label>
              </fieldset>
              {(draft.borrowing === 'bank' || draft.borrowing === 'asset') && (
                <label className="gf-field">
                  Date borrowed
                  <input
                    type="date"
                    value={draft.borrowedOn}
                    max={draft.date || undefined}
                    onChange={(event) => {
                      const borrowedOn = event.target.value;
                      // A picked bank line belongs to the old date's search, so it is picked again.
                      setDraft((current) => ({
                        ...current,
                        borrowedOn,
                        borrowEntry: current.borrowEntry?.mode === 'existing' ? null : current.borrowEntry,
                      }));
                    }}
                  />
                </label>
              )}
              {draft.borrowing === 'bank' && (
                <PostOnce
                  name="loan-deposit-entry"
                  value={draft.borrowEntry}
                  onChange={(entry) => setDraft((current) => ({ ...current, borrowEntry: entry }))}
                  query={candidateQuery(draft.bankId, dollars(draft.balance), draft.borrowedOn)}
                />
              )}
              {draft.borrowing === 'asset' && (
                <label className="gf-field">
                  Asset it paid for
                  <select value={draft.borrowAssetId} onChange={text('borrowAssetId')}>
                    <option value="">Choose one</option>
                    {overview.assetAccounts.map((account) => (
                      <option key={account.accountId} value={account.accountId}>
                        {account.code} {account.name}
                      </option>
                    ))}
                  </select>
                </label>
              )}
            </div>
          )}

          <div className="gf-stats">
            <div className="gf-stat">
              <span>Principal (payment - interest)</span>
              <strong>{principal !== null ? usd(principal) : '—'}</strong>
            </div>
            <div className="gf-stat">
              <span>Loan balance now</span>
              <strong>{picked !== null ? usd(picked.balance) : '—'}</strong>
            </div>
            <div className="gf-stat">
              <span>After this payment</span>
              <strong>{after !== null ? usd(after) : '—'}</strong>
            </div>
          </div>

          <PostOnce
            name="loan-payment-entry"
            value={draft.entry}
            onChange={(entry) => setDraft((current) => ({ ...current, entry }))}
            query={candidateQuery(draft.bankId, payment, draft.date)}
          />

          {body !== null && checking && <p className="muted">Checking the entry…</p>}
          {preview !== null && preview.borrowing !== null && (
            <PostingPreview
              lines={preview.borrowing.lines}
              debit={preview.borrowing.debit}
              credit={preview.borrowing.credit}
              balances={preview.borrowing.balances}
            />
          )}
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
              Save split
            </button>
            <button type="button" className="btn" onClick={cancel}>Cancel</button>
          </div>
        </>
      )}
    </>
  );
}
