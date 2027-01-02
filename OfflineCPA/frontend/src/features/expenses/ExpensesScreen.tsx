import { Fragment, useCallback, useEffect, useRef, useState } from 'react';

import { ApiError } from '../../shared/api';

import {
  answerInsurance,
  deleteExpense,
  editExpense,
  getBooksKind,
  linkInsuranceDeposit,
  listAccounts,
  listExpenses,
  postExpense,
  updateExpense,
  type Account,
  type ExpenseDetails,
  type ExpenseRow,
  type PaidWith,
  type PersonalCardChoice,
} from './api';

import { listVendorRefs, vendorMatchesPayee, type VendorRef } from '../../shared/vendors';
import {
  fromCents,
  leftToSplitCents,
  money,
  splitsAddUp,
  toCents,
  toSplitLines,
  type SplitDraft,
} from '../../shared/splits';

import { ExpenseCorrection, type Correction } from './ExpenseCorrection';
import { InsuranceQuestion } from './InsuranceQuestion';
import { MoneyIn } from './MoneyIn';

import './expenses.css';
import { appDate } from '../../shared/dates';

const errorText = (error: unknown) =>
  error instanceof ApiError ? error.message : 'Something went wrong. Try again.';

/** TD-073: IRS Pub 463, documentary evidence: not needed when an expense other than lodging is under $75. */
const RECEIPT_FROM = 75;
/** BG-310: lodging needs a receipt at any amount. The hint is worded as "if", because a travel line is not always a hotel. */
const LODGING_PAYEE = /\b(hotel|motel|inn|lodging)\b/i;
const LODGING_ACCOUNT = /travel|lodging|hotel/i;

type Filter = 'all' | 'needs a category' | 'needs paid with' | 'no receipt' | 'matched' | 'posted';

const FILTERS: Filter[] = ['all', 'needs a category', 'needs paid with', 'no receipt', 'matched', 'posted'];

const PAID_WITH: Record<PaidWith, string> = {
  debitOrBank: 'Debit or bank',
  businessCard: 'Business card',
  cash: 'Cash',
  personalCard: 'Personal card',
  notKnown: 'Not known',
};

const PAID_WITH_ORDER: PaidWith[] = ['notKnown', 'businessCard', 'debitOrBank', 'cash', 'personalCard'];
const HOUSEHOLD_ORDER: PaidWith[] = ['notKnown', 'debitOrBank', 'businessCard', 'cash'];

const STATUS_LABEL: Record<ExpenseRow['status'], string> = {
  needsDetails: 'Needs details',
  needsPaidWith: 'Needs paid with',
  matched: 'Matches a card line already in your books',
  readyToPost: 'Ready to post',
  posted: 'Posted',
  deleted: 'Deleted',
};

/** The account the money came out of: cash from asset accounts; a business card from liability accounts; a personal card from the type the person's choice implies. */
const creditAccountOptions = (r: ExpenseRow, accounts: Account[]): Account[] => {
  if (r.paidWith === 'cash' || r.paidWith === 'debitOrBank') return accounts.filter((a) => a.type === 'asset' && a.isActive);
  if (r.paidWith === 'businessCard') return accounts.filter((a) => a.type === 'liability' && a.isActive);
  if (r.paidWith === 'personalCard') {
    if (r.personalCardChoice === 'payMeBackLater') return accounts.filter((a) => a.type === 'liability' && a.isActive);
    if (r.personalCardChoice === 'moneyIPutIn') return accounts.filter((a) => a.type === 'equity' && a.isActive);
  }
  return [];
};

/** The Expenses screen: filter the list, pick a category from the chart, say how it was paid, pick the account it came out of, post. */
const accountName = (accounts: Account[], id: string | null) => {
  if (!id) return '—';
  const account = accounts.find((a) => a.accountId === id);
  return account ? `${account.code} ${account.name}` : 'Not in your accounts';
};

export function ExpensesScreen() {
  const [rows, setRows] = useState<ExpenseRow[]>([]);
  const [loaded, setLoaded] = useState(false);
  const [accounts, setAccounts] = useState<Account[]>([]);
  const [filter, setFilter] = useState<Filter>('all');
  const [error, setError] = useState('');
  const [done, setDone] = useState('');
  const [posting, setPosting] = useState<string | null>(null);
  // null while unknown (loading or failed): the business checks stay on screen.
  const [kind, setKind] = useState<string | null>(null);
  const household = kind === 'household';
  const [vendors, setVendors] = useState<VendorRef[]>([]);
  const [vendorPick, setVendorPick] = useState<Record<string, string>>({});
  const [purposeDraft, setPurposeDraft] = useState<Record<string, string>>({});
  const [splits, setSplits] = useState<Record<string, SplitDraft[]>>({});

  const [correcting, setCorrecting] = useState<{ id: string; mode: Correction } | null>(null);
  // The id to focus once the panel is gone, so the keyboard never falls back to the top of the page.
  const focusNext = useRef<string | null>(null);
  useEffect(() => {
    if (!focusNext.current || correcting) return;
    document.getElementById(focusNext.current)?.focus();
    focusNext.current = null;
  });

  const load = useCallback(async () => {
    try {
      let accountsFailed = false;
      const [list, accts, vendorList, booksKind] = await Promise.all([
        listExpenses(),
        listAccounts().catch(() => {
          accountsFailed = true;
          return [] as Account[];
        }),
        listVendorRefs().catch(() => [] as VendorRef[]),
        getBooksKind().catch(() => null),
      ]);
      setKind(booksKind);
      setRows(list);
      setLoaded(true);
      setAccounts(accts);
      setVendors(vendorList);
      setError(accountsFailed ? 'Could not load your accounts, so the account pickers are empty. Reload to try again.' : '');
    } catch (err) {
      setError(errorText(err));
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  const onCategory = async (id: string, categoryAccountId: string) => {
    try {
      await updateExpense(id, { categoryAccountId: categoryAccountId || null });
      await load();
    } catch (err) {
      setError(errorText(err));
    }
  };

  const onPurpose = async (id: string, purpose: string) => {
    try {
      await updateExpense(id, { purpose });
      await load();
    } catch (err) {
      setError(errorText(err));
    }
  };

  const onChoice = async (id: string, personalCardChoice: PersonalCardChoice) => {
    try {
      await updateExpense(id, { personalCardChoice });
      await load();
    } catch (err) {
      setError(errorText(err));
    }
  };

  const onPaidWith = async (id: string, paidWith: PaidWith) => {
    try {
      await updateExpense(id, { paidWith });
      await load();
    } catch (err) {
      setError(errorText(err));
    }
  };

  const onCreditAccount = async (id: string, creditAccountId: string) => {
    try {
      await updateExpense(id, { creditAccountId: creditAccountId || null });
      await load();
    } catch (err) {
      setError(errorText(err));
    }
  };

  const onInsurance = async (change: () => Promise<unknown>, said: string): Promise<boolean> => {
    setDone('');
    try {
      await change();
      await load();
      setDone(said);
      return true;
    } catch (err) {
      setError(errorText(err));
      return false;
    }
  };

  const closeCorrection = (focusId: string) => {
    focusNext.current = focusId;
    setCorrecting(null);
  };

  const onEdit = async (id: string, details: ExpenseDetails) => {
    setDone('');
    const before = rows.find((r) => r.id === id);
    const after = await editExpense(id, details);
    await load();
    setDone(after.postedEntryId === before?.postedEntryId ? 'Saved.' : 'Saved. The old entry is reversed and one new entry is posted.');
    closeCorrection(`edit-${id}`);
  };

  const onDelete = async (id: string) => {
    setDone('');
    const result = await deleteExpense(id);
    await load();
    setDone(result.note);
    closeCorrection('expenses-done');
  };

  /** The vendor whose name matches the expense's payee text, whole words only; null when none matches. */
  const suggestedVendorId = (r: ExpenseRow): string | null =>
    vendors.find((vendor) => vendorMatchesPayee(vendor.name, r.paidTo))?.id ?? null;

  /** Opens the split editor with one line holding the whole amount, on the category already picked. */
  const openSplit = (r: ExpenseRow) => {
    setSplits((current) => ({
      ...current,
      [r.id]: [{ categoryAccountId: r.categoryAccountId ?? '', amount: r.amount.toFixed(2) }],
    }));
  };

  const closeSplit = (id: string) => {
    setSplits((current) => {
      const next = { ...current };
      delete next[id];
      return next;
    });
  };

  const editSplit = (id: string, index: number, patch: Partial<SplitDraft>) => {
    setSplits((current) => ({
      ...current,
      [id]: (current[id] ?? []).map((line, lineIndex) => (lineIndex === index ? { ...line, ...patch } : line)),
    }));
  };

  const addSplitLine = (id: string) => {
    setSplits((current) => ({ ...current, [id]: [...(current[id] ?? []), { categoryAccountId: '', amount: '' }] }));
  };

  const onPost = async (id: string) => {
    setPosting(id);
    setDone('');
    try {
      const row = rows.find((r) => r.id === id);
      const lines = splits[id];
      const result = await postExpense(
        id,
        row && !household ? vendorPick[id] ?? suggestedVendorId(row) ?? null : null,
        lines ? toSplitLines(lines) : undefined,
      );
      setDone(result.posted ? 'Posted as a balanced entry.' : result.note);
      closeSplit(id);
      await load();
    } catch (err) {
      setError(errorText(err));
    } finally {
      setPosting(null);
    }
  };

  const categoryName = (r: ExpenseRow) => accounts.find((a) => a.accountId === r.categoryAccountId)?.name;

  const needsPaidWith = (r: ExpenseRow) => r.status === 'needsPaidWith';
  const needsCategory = (r: ExpenseRow) => r.status !== 'posted' && !r.categoryAccountId && r.status !== 'matched';

  /** The first thing Post is still waiting for, in words; null when nothing is missing. */
  const missing = (r: ExpenseRow): string | null => {
    if (r.purposeRequired !== false && !r.purpose) return 'Needs a purpose';
    if (r.paidWith === 'notKnown') return STATUS_LABEL.needsPaidWith;
    if (!r.creditAccountId) {
      if (r.paidWith === 'personalCard' && !r.personalCardChoice) return 'Needs a choice for the personal card';
      return r.paidWith === 'businessCard' ? 'Needs a card account' : 'Needs an account it came out of';
    }
    const lines = splits[r.id];
    if (lines) return splitsAddUp(toCents(r.amount), lines) ? null : 'Split does not add up yet';
    return r.categoryAccountId ? null : 'Needs a category';
  };

  /** Post and the status read the same rule, so a row can never say ready while Post is off. */
  const canPost = (r: ExpenseRow) => r.status !== 'posted' && r.status !== 'matched' && missing(r) === null;
  const statusText = (r: ExpenseRow) => {
    const line = r.paidWith === 'debitOrBank' ? 'bank' : 'card';
    if (r.waitingForCardLine) return `Waiting for its ${line} line to post`;
    if (r.status === 'matched') return `Matches a ${line} line already in your books`;
    return (r.status === 'readyToPost' && missing(r)) || STATUS_LABEL[r.status];
  };

  const paidWithLabel = (p: PaidWith) => (household && p === 'businessCard' ? 'Credit Card' : PAID_WITH[p]);

  const visible = rows.filter((r) => {
    switch (filter) {
      case 'needs a category':
        return needsCategory(r);
      case 'needs paid with':
        return needsPaidWith(r);
      case 'no receipt':
        return !r.receiptKept;
      case 'matched':
        return r.status === 'matched';
      case 'posted':
        return r.status === 'posted';
      default:
        return true;
    }
  });

  const counts: Record<Filter, number> = {
    all: rows.length,
    'needs a category': rows.filter(needsCategory).length,
    'needs paid with': rows.filter(needsPaidWith).length,
    'no receipt': rows.filter((r) => !r.receiptKept).length,
    matched: rows.filter((r) => r.status === 'matched').length,
    posted: rows.filter((r) => r.status === 'posted').length,
  };

  return (
    <div className="expenses">
      {error && <p role="alert" className="error-line">{error}</p>}
      <div id="expenses-done" role="status" tabIndex={-1}>{done && <p className="ok-line">{done}</p>}</div>

      <div className="filters" role="group" aria-label="Filter expenses">
        {FILTERS.map((f) => (
          <button
            key={f}
            type="button"
            className={filter === f ? 'fchip active' : 'fchip'}
            aria-pressed={filter === f}
            onClick={() => setFilter(f)}
          >
            {loaded ? `${f} (${counts[f]})` : f}
          </button>
        ))}
      </div>

      <div className="table-scroll">
      <table className="data-grid">
        <thead>
          <tr>
            <th>Date</th>
            <th>Paid to</th>
            <th>Amount</th>
            {!household && <th>Purpose</th>}
            <th>Paid with</th>
            <th>{household ? 'Paid from' : 'Came out of'}</th>
            <th>Receipt</th>
            <th>Category</th>
            {!household && <th>Vendor (for 1099)</th>}
            <th>Status</th>
            <th scope="col"><span className="vh">Actions</span></th>
          </tr>
        </thead>
        <tbody>
          {visible.map((r) => {
            const lines = splits[r.id];
            const leftCents = lines ? leftToSplitCents(toCents(r.amount), lines) : 0;
            const categoryOptions = accounts.filter(
              (a) => (a.type === 'expense' && a.isActive) || a.accountId === r.categoryAccountId,
            );
            return (
            <Fragment key={r.id}>
            <tr>
              <td className="mono">{appDate(r.date)}</td>
              <td>{r.paidTo}</td>
              <td className="mono">{r.amount.toFixed(2)}</td>
              {!household && <td>
                <input
                  aria-label={`Purpose for ${r.paidTo}`}
                  value={purposeDraft[r.id] ?? r.purpose}
                  placeholder="Business purpose"
                  onChange={(e) => setPurposeDraft((current) => ({ ...current, [r.id]: e.target.value }))}
                  onBlur={(e) => {
                    if (e.target.value !== r.purpose) void onPurpose(r.id, e.target.value);
                  }}
                />
              </td>}
              <td>
                {r.status === 'posted' || r.status === 'matched' ? (
                  paidWithLabel(r.paidWith)
                ) : (
                  <select
                    aria-label={`Paid with for ${r.paidTo}`}
                    value={r.paidWith}
                    onChange={(e) => void onPaidWith(r.id, e.target.value as PaidWith)}
                  >
                    {(household && r.paidWith !== 'personalCard' ? HOUSEHOLD_ORDER : PAID_WITH_ORDER).map((p) => (
                      <option key={p} value={p}>
                        {paidWithLabel(p)}
                      </option>
                    ))}
                  </select>
                )}
                {r.paidWith === 'personalCard' && r.status !== 'posted' && (
                  <span className="choice-row">
                    <button
                      type="button"
                      className={r.personalCardChoice === 'payMeBackLater' ? 'fchip active' : 'fchip'}
                      aria-pressed={r.personalCardChoice === 'payMeBackLater'}
                      onClick={() => void onChoice(r.id, 'payMeBackLater')}
                    >
                      Pay me back later
                    </button>
                    <button
                      type="button"
                      className={r.personalCardChoice === 'moneyIPutIn' ? 'fchip active' : 'fchip'}
                      aria-pressed={r.personalCardChoice === 'moneyIPutIn'}
                      onClick={() => void onChoice(r.id, 'moneyIPutIn')}
                    >
                      Count it as money I put in
                    </button>
                  </span>
                )}
              </td>
              <td>
                {r.status !== 'posted' && (r.paidWith === 'businessCard' || (r.paidWith !== 'notKnown' && r.status !== 'matched')) ? (
                  <select
                    aria-label={`Account for ${r.paidTo}`}
                    value={r.creditAccountId ?? ''}
                    onChange={(e) => void onCreditAccount(r.id, e.target.value)}
                  >
                    <option value="">
                      {r.paidWith === 'personalCard' && !r.personalCardChoice
                        ? 'Pick a choice first…'
                        : r.paidWith === 'businessCard'
                          ? 'Which card account?'
                          : 'Pick the account…'}
                    </option>
                    {creditAccountOptions(r, accounts).map((a) => (
                      <option key={a.accountId} value={a.accountId}>
                        {a.code} {a.name}
                      </option>
                    ))}
                  </select>
                ) : (
                  <span className="muted">
                    {household && r.paidWith === 'notKnown' ? 'Choose how you paid first' : accountName(accounts, r.creditAccountId)}
                  </span>
                )}
              </td>
              <td>
                <span className={`status-pill ${r.receiptKept ? 'ok' : 'warn'}`}>{r.receiptKept ? 'kept' : 'no'}</span>
                {!household && !r.receiptKept && Number(r.amount) >= RECEIPT_FROM && (
                  <small style={{ display: 'block' }}>
                    Find the receipt. The IRS asks for one from $75 on travel, gifts and car costs, and for any hotel stay (
                    <a className="help-link" href="https://www.irs.gov/publications/p463" target="_blank" rel="noreferrer">Pub 463</a>).
                  </small>
                )}
                {!household && !r.receiptKept && Number(r.amount) < RECEIPT_FROM &&
                  (LODGING_PAYEE.test(`${r.paidTo} ${r.purpose}`) ||
                    LODGING_ACCOUNT.test(accounts.find((a) => a.accountId === r.categoryAccountId)?.name ?? '')) && (
                    <small style={{ display: 'block' }}>
                      If this was a hotel stay, find the receipt. The IRS asks for one for any hotel stay (
                      <a className="help-link" href="https://www.irs.gov/publications/p463" target="_blank" rel="noreferrer">Pub 463</a>).
                    </small>
                  )}
              </td>
              <td>
                {lines ? (
                  <div>
                    {lines.map((line, index) => (
                      <div key={index} className="choice-row">
                        <select
                          aria-label={`Split line ${index + 1} category for ${r.paidTo}`}
                          value={line.categoryAccountId}
                          onChange={(e) => editSplit(r.id, index, { categoryAccountId: e.target.value })}
                        >
                          <option value="">Pick a category…</option>
                          {categoryOptions.map((a) => (
                            <option key={a.accountId} value={a.accountId}>
                              {a.code} {a.name}
                            </option>
                          ))}
                        </select>
                        <input
                          type="text"
                          inputMode="decimal"
                          aria-label={`Split line ${index + 1} amount for ${r.paidTo}`}
                          value={line.amount}
                          onChange={(e) => editSplit(r.id, index, { amount: e.target.value })}
                        />
                      </div>
                    ))}
                    <button type="button" className="btn btn-quiet btn-sm" onClick={() => addSplitLine(r.id)}>
                      Add a split line
                    </button>
                    <p className="muted">Left to split: {money(fromCents(leftCents))}</p>
                  </div>
                ) : r.status === 'matched' ? (
                  <span className="muted">attaches to the card line</span>
                ) : (
                  <select
                    aria-label={`Category for ${r.paidTo}`}
                    value={r.categoryAccountId ?? ''}
                    disabled={r.status === 'posted'}
                    onChange={(e) => void onCategory(r.id, e.target.value)}
                  >
                    <option value="">Pick a category…</option>
                    {categoryOptions.map((a) => (
                      <option key={a.accountId} value={a.accountId}>
                        {a.code} {a.name}
                      </option>
                    ))}
                  </select>
                )}
                {household && !lines && categoryName(r) === 'Healthcare' && (
                  <InsuranceQuestion
                    row={r}
                    accounts={accounts}
                    onAnswer={(answer) => void onInsurance(() => answerInsurance(r.id, answer), 'Saved.')}
                    onLink={(entryId) =>
                      onInsurance(() => linkInsuranceDeposit(r.id, entryId), 'Deposit linked: it lowers Healthcare.')
                    }
                  />
                )}
                {household && categoryName(r) === 'Gifts and Donations' && r.amount >= 250 && (
                  <small style={{ display: 'block' }}>Keep the charity&#39;s written receipt.</small>
                )}
              </td>
              {!household && <td>
                {r.status === 'posted' || r.status === 'matched' ? (
                  <span className="muted">
                    {vendors.find((v) => v.id === (vendorPick[r.id] ?? suggestedVendorId(r)))?.name ?? '-'}
                  </span>
                ) : (
                  <select
                    aria-label={`Vendor for ${r.paidTo}`}
                    value={vendorPick[r.id] ?? suggestedVendorId(r) ?? ''}
                    onChange={(e) => setVendorPick((current) => ({ ...current, [r.id]: e.target.value }))}
                  >
                    <option value="">None</option>
                    {vendors.map((v) => (
                      <option key={v.id} value={v.id}>{v.name}</option>
                    ))}
                  </select>
                )}
              </td>}
              <td>
                <span
                  className={`status-pill ${
                    r.status === 'posted' ? 'ok' : r.status === 'matched' ? 'warn' : canPost(r) ? '' : 'warn'
                  }`}
                >
                  {statusText(r)}
                </span>
              </td>
              <td>
                <div className="choice-row">
                  {(['edit', 'delete'] as const).map((mode) => (
                    <button
                      key={mode}
                      id={`${mode}-${r.id}`}
                      type="button"
                      className="btn btn-quiet btn-sm"
                      aria-label={`${mode === 'edit' ? 'Edit' : 'Delete'} ${r.paidTo}`}
                      aria-expanded={correcting?.id === r.id && correcting.mode === mode}
                      onClick={() => setCorrecting({ id: r.id, mode })}
                    >
                      {mode === 'edit' ? 'Edit' : 'Delete'}
                    </button>
                  ))}
                </div>
                {r.status !== 'posted' && r.status !== 'matched' && (
                  <div className="choice-row">
                    {lines ? (
                      <button type="button" className="btn btn-quiet btn-sm" onClick={() => closeSplit(r.id)}>
                        Cancel the split
                      </button>
                    ) : (
                      <button
                        type="button"
                        className="btn btn-quiet btn-sm"
                        aria-label={`Split ${r.paidTo}`}
                        onClick={() => openSplit(r)}
                      >
                        Split
                      </button>
                    )}
                    <button
                      type="button"
                      className="btn btn-primary"
                      disabled={posting === r.id || !canPost(r)}
                      onClick={() => void onPost(r.id)}
                    >
                      Post
                    </button>
                  </div>
                )}
              </td>
            </tr>
            {correcting?.id === r.id && (
              <tr>
                <td colSpan={household ? 9 : 11}>
                  <ExpenseCorrection
                    row={r}
                    mode={correcting.mode}
                    onMode={(mode) => setCorrecting({ id: r.id, mode })}
                    onSave={(details) => onEdit(r.id, details)}
                    onDelete={() => onDelete(r.id)}
                    onClose={() => closeCorrection(`${correcting.mode}-${r.id}`)}
                  />
                </td>
              </tr>
            )}
            </Fragment>
            );
          })}
          {visible.length === 0 && (
            <tr><td colSpan={household ? 9 : 11} className="muted">
              {loaded
                ? 'No expenses here. Drop an expense report or a receipt into the Paper inbox.'
                : error ? 'Your expenses did not load.' : 'Loading your expenses…'}
            </td></tr>
          )}
        </tbody>
      </table>
      </div>
      {household && <MoneyIn accounts={accounts} />}
    </div>
  );
}
