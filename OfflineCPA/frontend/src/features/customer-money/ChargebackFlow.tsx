import { useEffect, useMemo, useState } from 'react';

import type { Entry } from '../../shared/EntryChoice';
import { appDate } from '../../shared/dates';
import { PostingPreview } from '../../shared/PostingPreview';
import { candidateQuery, dollars, errorText, usd, usePreview } from '../../shared/guided/helpers';
import { PostOnce } from '../../shared/guided/PostOnce';
import {
  getCustomerMoney,
  previewChargeback,
  previewChargebackWon,
  saveChargeback,
  saveChargebackWon,
  type ChargebackBody,
  type ChargebackWonBody,
  type CustomerMoneyOverview,
} from './api';
import { defaultFeeAccountId } from './BouncedPaymentFlow';

type Status = 'open' | 'won';

interface ChargebackDraft {
  status: Status;
  date: string;
  description: string;
  amount: string;
  fee: string;
  feeId: string;
  bankId: string;
  chargebackId: string;
  entry: Entry | null;
}

const CHARGEBACK_EMPTY: ChargebackDraft = {
  status: 'open',
  date: '',
  description: '',
  amount: '',
  fee: '',
  feeId: '',
  bankId: '',
  chargebackId: '',
  entry: null,
};

/** A new chargeback: the disputed sale leaves income, the fee is an expense, and the bank is down by both. */
function openBody(draft: ChargebackDraft, amount: number | null, fee: number | null, feeAccountId: string): ChargebackBody | null {
  if (amount === null || amount <= 0 || fee === null || fee < 0 || !draft.date || !draft.bankId || draft.entry === null) return null;
  if (draft.entry.mode === 'existing' && draft.entry.entryId === '') return null;
  if (fee > 0 && !feeAccountId) return null;
  return {
    date: draft.date,
    description: draft.description.trim() || null,
    amount,
    fee,
    feeAccountId: fee > 0 ? feeAccountId : null,
    bankAccountId: draft.bankId,
    entry: draft.entry,
  };
}

/** A chargeback won: the money comes back once. The amount is the open chargeback's, so only the bank and date are picked. */
function wonBody(draft: ChargebackDraft): ChargebackWonBody | null {
  if (!draft.chargebackId || !draft.date || !draft.bankId || draft.entry === null) return null;
  if (draft.entry.mode === 'existing' && draft.entry.entryId === '') return null;
  return { date: draft.date, chargebackEntryId: draft.chargebackId, bankAccountId: draft.bankId, entry: draft.entry };
}

/** Chargeback: the card processor took back a sale. Choosing Won later posts the money back once. */
export function ChargebackFlow() {
  const [overview, setOverview] = useState<CustomerMoneyOverview | null>(null);
  const [loadError, setLoadError] = useState('');
  const [draft, setDraft] = useState<ChargebackDraft>(CHARGEBACK_EMPTY);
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

  const set = <K extends keyof ChargebackDraft>(field: K, value: ChargebackDraft[K]) => setDraft((current) => ({ ...current, [field]: value }));

  const amount = dollars(draft.amount);
  const fee = draft.fee.trim() === '' ? 0 : dollars(draft.fee);
  const feeAccountId = draft.feeId || defaultFeeAccountId(overview?.expenseAccounts ?? []);
  const chargeback = overview?.openChargebacks.find((c) => c.entryId === draft.chargebackId);
  const openRequest = useMemo(
    () => (draft.status === 'open' ? openBody(draft, amount, fee, feeAccountId) : null),
    [draft, amount, fee, feeAccountId],
  );
  const wonRequest = useMemo(() => (draft.status === 'won' ? wonBody(draft) : null), [draft]);
  const openPreview = usePreview(openRequest, previewChargeback);
  const wonPreview = usePreview(wonRequest, previewChargebackWon);
  const active = draft.status === 'open' ? openPreview : wonPreview;
  const request = draft.status === 'open' ? openRequest : wonRequest;
  const canSave = active.preview !== null && active.preview.entry.balances && !saving;

  // The bank line to look for: the money out (the charge plus the fee) for a new chargeback, the money back for a won one.
  const moneyOut = amount !== null && fee !== null ? Math.round((amount + fee) * 100) / 100 : null;
  const bankAmount = draft.status === 'won' ? (chargeback?.amount ?? null) : moneyOut;
  const query = bankAmount !== null && draft.bankId ? candidateQuery(draft.bankId, bankAmount, draft.date) : null;

  // Both a new chargeback and a won one reload the overview, so the lists stay true.
  const finish = (text: string) => {
    setSavedText(text);
    setDraft(CHARGEBACK_EMPTY);
    setSaving(false);
    getCustomerMoney()
      .then(setOverview)
      .catch((error: unknown) => setLoadError(errorText(error)));
  };

  const save = async () => {
    if (!canSave) return;
    setSaving(true);
    setSaveError('');
    try {
      if (openRequest) {
        await saveChargeback(openRequest);
        const bankTotal = Math.round((openRequest.amount + openRequest.fee) * 100) / 100;
        finish(`Saved. Income went down by ${usd(openRequest.amount)}. The bank is down by ${usd(bankTotal)}.`);
      } else if (wonRequest && chargeback) {
        await saveChargebackWon(wonRequest);
        finish(`Saved. ${usd(chargeback.amount)} is back in the bank and in income, once.`);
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
          <h3>A customer disputed a card charge</h3>
          <div className="gf-fields">
            <label className="gf-field">
              Status
              <select value={draft.status} onChange={(e) => set('status', e.target.value as Status)}>
                <option value="open">Lost or still open</option>
                <option value="won">Won, money returned</option>
              </select>
            </label>
            {draft.status === 'open' ? (
              <>
                <label className="gf-field">
                  Date the charge was disputed
                  <input type="date" value={draft.date} onChange={(e) => set('date', e.target.value)} />
                </label>
                <label className="gf-field">
                  Charge disputed ($)
                  <input type="text" inputMode="decimal" value={draft.amount} onChange={(e) => set('amount', e.target.value)} />
                </label>
                <label className="gf-field">
                  Dispute fee ($)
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
                <label className="gf-field">
                  What was disputed (optional)
                  <input type="text" value={draft.description} onChange={(e) => set('description', e.target.value)} />
                </label>
              </>
            ) : (
              <>
                <label className="gf-field">
                  Disputed charge
                  <select value={draft.chargebackId} onChange={(e) => set('chargebackId', e.target.value)}>
                    <option value="">Choose one</option>
                    {overview.openChargebacks.map((c) => (
                      <option key={c.entryId} value={c.entryId}>{appDate(c.date)}, {usd(c.amount)}</option>
                    ))}
                  </select>
                </label>
                <label className="gf-field">
                  Date the money came back
                  <input type="date" value={draft.date} onChange={(e) => set('date', e.target.value)} />
                </label>
              </>
            )}
            <label className="gf-field">
              Bank or card account
              <select value={draft.bankId} onChange={(e) => set('bankId', e.target.value)}>
                <option value="">Choose one</option>
                {overview.bankAccounts.map((account) => (
                  <option key={account.accountId} value={account.accountId}>{account.code} {account.name}</option>
                ))}
              </select>
            </label>
          </div>
          {draft.status === 'won' && overview.openChargebacks.length === 0 && (
            <p className="muted">No chargeback is still open. Record a new one first.</p>
          )}
          {draft.status === 'open' && (
            <p className="muted">If you win the dispute later, choose Won and the returned money posts back to income once.</p>
          )}
          {draft.status === 'won' && chargeback && (
            <p className="muted">
              {usd(chargeback.amount)} goes back to income once. The fee stays an expense; it is not in this entry.
            </p>
          )}

          <PostOnce
            name={draft.status === 'open' ? 'chargeback-entry' : 'chargeback-won-entry'}
            value={draft.entry}
            onChange={(entry) => set('entry', entry)}
            query={query}
          />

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
            <button type="button" className="btn" onClick={() => setDraft(CHARGEBACK_EMPTY)}>Cancel</button>
          </div>
        </>
      )}
    </>
  );
}
