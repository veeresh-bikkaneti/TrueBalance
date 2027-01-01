import { useEffect, useMemo, useRef, useState, type ChangeEvent } from 'react';

import { filterBankOrCardAccounts } from '../../shared/accounts';
import { ApiError, type MatchedLine } from '../../shared/api';
import { appDate } from '../../shared/dates';
import { CandidateSelect, EntryChoice, type CandidateQuery, type Entry } from '../../shared/EntryChoice';
import { money, parseCents } from '../../shared/splits';
import { uploadPapers } from '../../shared/uploads';
import { useBookTaxYearState } from '../../shared/useBookTaxYear';

import {
  addShareholder,
  createTaxPayment,
  deleteTaxPayment,
  downloadTaxPaymentsCsv,
  getTaxPayments,
  listLedgerAccounts,
  updateTaxPayment,
  type LedgerAccount,
  type SaveTaxPaymentBody,
  type TaxPaymentRow,
  type TaxPaymentsOverview,
} from './api';

import './tax-payments.css';

type Duplicate = { id: string; matched?: MatchedLine };

/** The server's code for a bank line or entry that already holds this money. The screen keys off the code, never the sentence. */
const duplicateLine = (error: unknown): Duplicate | null =>
  error instanceof ApiError && error.code === 'possible_duplicate' && error.matchedLineId
    ? { id: error.matchedLineId, matched: error.matched }
    : null;

/** The entry and the confirmed lines a save sends. Only what the person chose is added. */
interface Submit {
  entry?: Entry;
  differentFromLineIds?: string[];
}

const withChoice = (body: SaveTaxPaymentBody, submit: Submit): SaveTaxPaymentBody => ({
  ...body,
  ...(submit.entry ? { entry: submit.entry } : {}),
  ...(submit.differentFromLineIds?.length ? { differentFromLineIds: submit.differentFromLineIds } : {}),
});

/** Two choices after a possible duplicate. "Different payment" asks once before it saves. */
function DuplicateChoice({ matched, busy, onUse, onDifferent }: {
  matched?: MatchedLine;
  busy: boolean;
  onUse: () => void;
  onDifferent: () => void;
}) {
  const [confirming, setConfirming] = useState(false);
  return (
    <div className="tp-row">
      {matched && (
        <p className="tp-match">
          Matching entry: {[appDate(matched.date), usd(Math.abs(matched.amount)), matched.memo].filter(Boolean).join(', ')}
        </p>
      )}
      <button type="button" className="btn" disabled={busy} onClick={onUse}>Use this bank line</button>
      {confirming ? (
        <>
          <p className="muted">Both will count in your totals. The bank line stays as it is.</p>
          <button type="button" className="btn btn-primary" disabled={busy} onClick={onDifferent}>Save as a different payment</button>
        </>
      ) : (
        <button type="button" className="btn" disabled={busy} onClick={() => setConfirming(true)}>This is a different payment</button>
      )}
    </div>
  );
}

const HOUSEHOLD = 'household';
const S_CORP = 's-corporation';

const errorText = (error: unknown) =>
  error instanceof ApiError ? error.message : 'Something went wrong. Try again.';

/** Dollars from "1500.00" or "1,500", or null when it is not a positive amount. */
const parseAmount = (raw: string): number | null => {
  const cents = parseCents(raw.replace(/[,\s]/g, ''));
  return cents !== null && cents > 0 ? cents / 100 : null;
};

/** "$1,800.00": money() gives the digits only, so this adds the dollar sign and the commas. */
const usd = (value: number) => {
  const [whole, cents] = money(Math.abs(value)).split('.');
  return `${value < 0 ? '-' : ''}$${whole.replace(/\B(?=(\d{3})+(?!\d))/g, ',')}.${cents}`;
};

const BOOKS_LABEL: Record<string, string> = {
  'sole-proprietor': 'sole proprietor',
  [S_CORP]: 'S corporation',
  [HOUSEHOLD]: 'household',
};

const TYPE_LABEL: Record<string, string> = {
  estimated: 'Estimated payment',
  overpayment: 'Overpayment applied',
  extension: 'Extension payment',
};

const ENTRY_NOTE = 'Changing the amount or date reverses the old entry and posts one new one. If the record uses an entry already in books, editing only changes the tag; the entry stays.';
const DELETE_NOTE = 'The record is removed. Totals skip reversed entries. An entry this record posted is reversed once. An entry that was already in books is only untagged, never reversed.';
const HOUSEHOLD_HELP = 'Recorded only. Nothing posts. A linked bank payment keeps its own entry and category, so it is counted once.';
const RECORD_ONLY_HELP = 'Personal account or overpayment applied: recorded only, nothing posts.';
const OWNER_HELP = 'Your own tax from the business bank: posts to Owner Draws. It is not a business expense.';
const SHAREHOLDER_HELP = "A shareholder's tax posts as their distribution.";

function whoOptions(booksKind: string | null): [string, string][] {
  return booksKind === S_CORP
    ? [['shareholder', 'A shareholder'], ['company', 'The company only']]
    : [['you', 'You'], ['spouse', 'Spouse']];
}

function yearChoices(year: number): number[] {
  return [year, year - 1, year + 1];
}

interface Draft {
  who: string;
  shareholderId: string;
  paidTo: '' | 'federal' | 'state';
  stateName: string;
  type: string;
  /** '' until chosen, 'none' for no quarter, otherwise '1' to '4'. */
  quarter: string;
  datePaid: string;
  amount: string;
  confirmation: string;
  /** '' until chosen, 'personal' for a personal account, otherwise a ledger account id. */
  paidFrom: string;
  companyAccountId: string;
  paperId: string | null;
  entry: Entry | null;
}

const EMPTY_DRAFT: Draft = {
  who: '',
  shareholderId: '',
  paidTo: '',
  stateName: '',
  type: 'estimated',
  quarter: '',
  datePaid: '',
  amount: '',
  confirmation: '',
  paidFrom: '',
  companyAccountId: '',
  paperId: null,
  entry: null,
};

const isAccountId = (value: string) => value !== '' && value !== 'personal';

/** Something posts: business money, not household, not an overpayment. */
const postsFor = (booksKind: string | null, draft: Pick<Draft, 'type' | 'paidFrom'>) =>
  booksKind !== HOUSEHOLD && draft.type !== 'overpayment' && isAccountId(draft.paidFrom);

function addBody(draft: Draft, booksKind: string | null, taxYear: number, amount: number): SaveTaxPaymentBody {
  const needsEntry = booksKind === HOUSEHOLD || postsFor(booksKind, draft);
  return {
    taxYear,
    who: draft.who,
    shareholderId: draft.who === 'shareholder' && draft.shareholderId ? draft.shareholderId : null,
    federal: draft.paidTo === 'federal',
    stateName: draft.paidTo === 'state' && draft.stateName.trim() ? draft.stateName.trim() : null,
    type: draft.type,
    quarter: draft.type === 'extension' || draft.quarter === '' || draft.quarter === 'none' ? null : Number(draft.quarter),
    datePaid: draft.datePaid,
    amount,
    confirmation: draft.confirmation.trim() || null,
    paidFromAccountId: isAccountId(draft.paidFrom) ? draft.paidFrom : null,
    companyAccountId: draft.who === 'company' && draft.companyAccountId ? draft.companyAccountId : null,
    paperId: draft.paperId,
    entry: needsEntry ? draft.entry : null,
  };
}

/** A change keeps every field the form does not show, and sends the entry choice the saved record needs. */
function editBody(row: TaxPaymentRow, datePaid: string, amount: number, quarter: string): SaveTaxPaymentBody {
  return {
    taxYear: row.taxYear,
    who: row.who,
    shareholderId: row.shareholderId,
    federal: row.federal,
    stateName: row.stateName,
    type: row.type,
    quarter: row.type === 'extension' || quarter === 'none' ? null : Number(quarter),
    datePaid,
    amount,
    confirmation: row.confirmation,
    paidFromAccountId: row.paidFromAccountId,
    companyAccountId: row.companyAccountId,
    paperId: row.paperId,
    entry:
      row.entryMode === 'posted'
        ? { mode: 'new' }
        : row.entryMode === 'linked' && row.entryId
          ? { mode: 'existing', entryId: row.entryId }
          : null,
  };
}

const quarterOptions = (
  <>
    <option value="1">Q1</option>
    <option value="2">Q2</option>
    <option value="3">Q3</option>
    <option value="4">Q4</option>
    <option value="none">No quarter</option>
  </>
);

export function TaxPaymentsScreen() {
  const { taxYear: bookYear, settled: bookYearSettled } = useBookTaxYearState();
  const [pickedYear, setPickedYear] = useState<number | null>(null);
  // Load once, for the books' year. Until that read settles, a calendar-year guess would load a year first and then load again.
  const yearReady = pickedYear !== null || bookYearSettled;
  const year = pickedYear ?? bookYear ?? new Date().getFullYear();

  const [overview, setOverview] = useState<TaxPaymentsOverview | null>(null);
  const [accounts, setAccounts] = useState<LedgerAccount[]>([]);
  const [version, setVersion] = useState(0);
  const [loadError, setLoadError] = useState('');

  const [addOpen, setAddOpen] = useState(false);
  const [draft, setDraft] = useState<Draft>(EMPTY_DRAFT);
  const [amountError, setAmountError] = useState('');
  const [dateError, setDateError] = useState('');
  const [formError, setFormError] = useState('');
  const [dupLine, setDupLine] = useState<Duplicate | null>(null);
  const [confirmedLines, setConfirmedLines] = useState<string[]>([]);
  const clearDuplicate = () => {
    setDupLine(null);
    setConfirmedLines([]);
  };
  const [saved, setSaved] = useState(false);
  const [busy, setBusy] = useState(false);
  const [newShareholder, setNewShareholder] = useState('');
  const fileInput = useRef<HTMLInputElement>(null);

  const [editing, setEditing] = useState<TaxPaymentRow | null>(null);
  const [editDate, setEditDate] = useState('');
  const [editAmount, setEditAmount] = useState('');
  const [editQuarter, setEditQuarter] = useState('none');
  const [editError, setEditError] = useState('');
  const [editDupLine, setEditDupLine] = useState<Duplicate | null>(null);
  const [editConfirmed, setEditConfirmed] = useState<string[]>([]);
  /** null: the manual picker is closed. '': open, nothing chosen yet. */
  const [editPick, setEditPick] = useState<string | null>(null);
  const clearEditDuplicate = () => {
    // A new date or amount makes the chosen entry stale, so the choice goes and the picker stays.
    setEditPick((pick) => (pick === null ? null : ''));
    setEditDupLine(null);
    setEditConfirmed([]);
  };
  const [confirmRow, setConfirmRow] = useState<TaxPaymentRow | null>(null);
  const [actionError, setActionError] = useState('');
  // The element to focus once the next overview lands: a reload can unmount the list the key press came from.
  const focusAfterLoad = useRef<string | null>(null);
  useEffect(() => {
    if (!focusAfterLoad.current || (!overview && !loadError)) return;
    document.getElementById(focusAfterLoad.current)?.focus();
    focusAfterLoad.current = null;
  }, [overview, loadError]);

  useEffect(() => {
    if (!yearReady) return;
    let active = true;
    getTaxPayments(year)
      .then((data) => {
        if (!active) return;
        setOverview(data);
        setLoadError('');
      })
      .catch((error: unknown) => {
        if (active) setLoadError(errorText(error));
      });
    return () => {
      active = false;
    };
  }, [year, version, yearReady]);

  useEffect(() => {
    let active = true;
    listLedgerAccounts()
      .then((list) => {
        if (active) setAccounts(list);
      })
      .catch(() => {
        if (active) setLoadError('Could not read your accounts. Try again.');
      });
    return () => {
      active = false;
    };
  }, []);

  const booksKind = overview?.booksKind ?? null;
  const bankAccounts = useMemo(() => filterBankOrCardAccounts(accounts), [accounts]);
  const nonBank = useMemo(() => {
    const bankIds = new Set(bankAccounts.map((a) => a.accountId));
    return accounts.filter((a) => a.isActive && !bankIds.has(a.accountId));
  }, [accounts, bankAccounts]);
  // Never income; federal also never an expense or 5600 (the server refuses all of these as well).
  const stateAccounts = nonBank.filter((a) => a.type !== 'revenue');
  const federalAccounts = stateAccounts.filter((a) => a.type !== 'expense' && a.code !== '5600');
  const accountName = (a: LedgerAccount) => `${a.code} ${a.name}`;

  const draftAmount = parseAmount(draft.amount);
  const query: CandidateQuery | null =
    isAccountId(draft.paidFrom) && draftAmount !== null && draft.datePaid
      ? { accountId: draft.paidFrom, amount: draftAmount, date: draft.datePaid }
      : null;
  const posts = postsFor(booksKind, draft);

  const updateDraft = (patch: Partial<Draft>) => {
    setSaved(false);
    setFormError('');
    if ('amount' in patch || 'datePaid' in patch || 'paidFrom' in patch) clearDuplicate();
    setDraft((current) => ({ ...current, ...patch }));
  };

  const helpLine =
    booksKind === HOUSEHOLD
      ? HOUSEHOLD_HELP
      : booksKind !== null && (draft.type === 'overpayment' || draft.paidFrom === 'personal')
        ? RECORD_ONLY_HELP
        : posts && (draft.who === 'you' || draft.who === 'spouse')
          ? OWNER_HELP
          : posts && draft.who === 'shareholder'
            ? SHAREHOLDER_HELP
            : null;

  const saveDraft = async (submit: Submit = {}) => {
    const amount = parseAmount(draft.amount);
    setAmountError(amount === null ? 'Enter an amount, like 1500.00.' : '');
    setDateError(draft.datePaid ? '' : 'Choose the date you paid.');
    if (amount === null || !draft.datePaid) return;
    if (draft.entry?.mode === 'existing' && !draft.entry.entryId) {
      setFormError('Choose the entry already in your books.');
      return;
    }
    setBusy(true);
    try {
      await createTaxPayment(withChoice(addBody(draft, booksKind, year, amount), submit));
      setDraft(EMPTY_DRAFT);
      clearDuplicate();
      setSaved(true);
      setVersion((count) => count + 1);
    } catch (error) {
      setFormError(errorText(error));
      setDupLine(duplicateLine(error));
    } finally {
      setBusy(false);
    }
  };

  const attach = async (files: FileList | null) => {
    const file = files?.[0];
    if (!file) return;
    setBusy(true);
    try {
      const { ids } = await uploadPapers([file]);
      updateDraft({ paperId: ids[0] ?? null });
    } catch (error) {
      setFormError(errorText(error));
    } finally {
      setBusy(false);
    }
  };

  const saveNewShareholder = async () => {
    const name = newShareholder.trim();
    if (!name) return;
    setBusy(true);
    try {
      const row = await addShareholder(name);
      setNewShareholder('');
      updateDraft({ shareholderId: row.id });
      setVersion((count) => count + 1);
    } catch (error) {
      setFormError(errorText(error));
    } finally {
      setBusy(false);
    }
  };

  const startEdit = (row: TaxPaymentRow) => {
    setConfirmRow(null);
    setActionError('');
    setEditError('');
    clearEditDuplicate();
    setEditPick(null);
    setEditing(row);
    setEditDate(row.datePaid);
    setEditAmount(String(row.amount));
    setEditQuarter(row.quarter === null ? 'none' : String(row.quarter));
  };

  const saveEdit = async (submit: Submit = {}) => {
    if (!editing) return;
    const amount = parseAmount(editAmount);
    if (amount === null) return setEditError('Enter an amount, like 1500.00.');
    if (!editDate) return setEditError('Choose the date you paid.');
    if (!submit.entry && editPick === '') return setEditError('Choose the entry already in your books.');
    setBusy(true);
    try {
      const body = editBody(editing, editDate, amount, editQuarter);
      await updateTaxPayment(editing.id, withChoice(body, editPick && !submit.entry ? { entry: { mode: 'existing', entryId: editPick } } : submit));
      focusAfterLoad.current = `tp-change-${editing.id}`;
      setEditing(null);
      setVersion((count) => count + 1);
    } catch (error) {
      setEditError(errorText(error));
      setEditDupLine(duplicateLine(error));
    } finally {
      setBusy(false);
    }
  };

  const confirmDelete = async () => {
    if (!confirmRow) return;
    setBusy(true);
    try {
      await deleteTaxPayment(confirmRow.id);
      focusAfterLoad.current = 'tp-payments';
      setConfirmRow(null);
      setVersion((count) => count + 1);
    } catch (error) {
      setActionError(errorText(error));
    } finally {
      setBusy(false);
    }
  };

  const exportCsv = async () => {
    setActionError('');
    try {
      await downloadTaxPaymentsCsv(year);
    } catch (error) {
      setActionError(errorText(error));
    }
  };

  const who = (row: TaxPaymentRow) =>
    row.who === 'shareholder' ? row.shareholderName ?? 'Shareholder' : row.who === 'company' ? 'The company' : row.who === 'spouse' ? 'Spouse' : 'You';

  const loading = !overview && !loadError;
  // The one status region: always mounted, so a screen reader hears each new message as its text changes.
  const statusText = loading
    ? 'Loading your payments…'
    : saved
      ? 'Payment saved.'
      : addOpen && draft.paperId
        ? 'Confirmation attached.'
        : '';

  return (
    <div className="tax-payments">
      {yearReady && (
        <label className="tp-field tp-year">
          Tax year
          <select
            value={year}
            onChange={(event) => {
              setOverview(null);
              setEditing(null);
              setConfirmRow(null);
              setPickedYear(Number(event.target.value));
            }}
          >
            {yearChoices(year).map((choice) => (
              <option key={choice} value={choice}>
                {choice}
              </option>
            ))}
          </select>
        </label>
      )}

      {loadError && <p role="alert" className="tp-error">{loadError}</p>}
      <p role="status" className={loading ? 'muted' : 'tp-ok'}>{statusText}</p>

      {overview && (
        <section className="tp-panel" aria-labelledby="tp-payments">
          <h2 id="tp-payments" tabIndex={-1}>Payments</h2>
          <div className="tp-stats">
            <div className="tp-stat">
              <span>IRS (federal) total</span>
              <strong>{usd(overview.federalTotal)}</strong>
            </div>
            <div className="tp-stat">
              <span>State total</span>
              <strong>{usd(overview.stateTotal)}</strong>
            </div>
          </div>

          {overview.payments.length === 0 ? (
            <p className="muted">No payments yet. Record your first payment below.</p>
          ) : (
            <div className="table-scroll">
              <table>
                <caption>You choose the quarter. The app does not set amounts or due dates.</caption>
                <thead>
                  <tr>
                    <th scope="col">Date paid</th>
                    <th scope="col">Counts toward</th>
                    <th scope="col">For</th>
                    <th scope="col">Paid to</th>
                    <th scope="col">Type</th>
                    <th scope="col" className="num">Amount</th>
                    <th scope="col">Proof</th>
                    <th scope="col">Actions</th>
                  </tr>
                </thead>
                <tbody>
                  {overview.payments.map((row, index) => (
                    <tr key={row.id}>
                      <td data-label="Date paid">{appDate(row.datePaid)}</td>
                      <td data-label="Counts toward">{row.quarter ? `Q${row.quarter}` : 'No quarter'}</td>
                      <td data-label="For">{who(row)}</td>
                      <td data-label="Paid to">{row.federal ? 'IRS (federal)' : `State: ${row.stateName ?? ''}`}</td>
                      <td data-label="Type">{TYPE_LABEL[row.type] ?? row.type}</td>
                      <td data-label="Amount" className="num">
                        {usd(row.amount)}
                        {row.entryReversed && <small> Entry reversed, not counted</small>}
                      </td>
                      <td data-label="Proof">{row.paperId ? 'In paper inbox' : 'None attached'}</td>
                      <td data-label="Actions">
                        <span className="tp-row">
                          <button type="button" className="btn" id={`tp-change-${row.id}`} aria-label={`Edit payment ${index + 1}`} onClick={() => startEdit(row)}>
                            Edit
                          </button>
                          <button
                            type="button"
                            className="btn"
                            id={`tp-delete-${row.id}`}
                            aria-label={`Delete payment ${index + 1}`}
                            onClick={() => {
                              setEditing(null);
                              setActionError('');
                              setConfirmRow(row);
                            }}
                          >
                            Delete
                          </button>
                        </span>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}

          {editing && (
            <section className="tp-form" aria-label="Edit payment">
              <div className="tp-fields">
                <label className="tp-field">
                  Date paid
                  <input type="date" value={editDate} onChange={(e) => { setEditDate(e.target.value); clearEditDuplicate(); }} />
                </label>
                <label className="tp-field">
                  Amount ($)
                  <input type="text" inputMode="decimal" value={editAmount} onChange={(e) => { setEditAmount(e.target.value); clearEditDuplicate(); }} />
                </label>
                <label className="tp-field">
                  Quarter it counts toward
                  <select value={editing.type === 'extension' ? 'none' : editQuarter} disabled={editing.type === 'extension'} onChange={(e) => setEditQuarter(e.target.value)}>
                    {quarterOptions}
                  </select>
                </label>
              </div>
              <p className="muted">{ENTRY_NOTE}</p>
              {editError && <p role="alert" className="tp-error">{editError}</p>}
              {editDupLine && editError && (
                <DuplicateChoice
                  key={editDupLine.id}
                  matched={editDupLine.matched}
                  busy={busy}
                  onUse={() => saveEdit({ entry: { mode: 'existing', entryId: editDupLine.id } })}
                  onDifferent={() => {
                    const ids = [...editConfirmed, editDupLine.id];
                    setEditConfirmed(ids);
                    saveEdit({ entry: { mode: 'new' }, differentFromLineIds: ids });
                  }}
                />
              )}
              {editDupLine && editError && editPick === null && editing.paidFromAccountId && (
                <button type="button" className="btn" disabled={busy} onClick={() => { setEditError(''); setEditPick(''); }}>
                  Use an entry already in books
                </button>
              )}
              {editPick !== null && editing.paidFromAccountId && (
                <CandidateSelect
                  query={{ accountId: editing.paidFromAccountId, amount: parseAmount(editAmount) ?? 0, date: editDate }}
                  value={editPick}
                  onChange={setEditPick}
                />
              )}
              <div className="tp-row">
                <button type="button" className="btn btn-primary" disabled={busy} onClick={() => saveEdit()}>Save changes</button>
                <button
                  type="button"
                  className="btn"
                  onClick={() => {
                    setEditing(null);
                    document.getElementById(`tp-change-${editing.id}`)?.focus();
                  }}
                >
                  Cancel
                </button>
                <button type="button" className="btn" onClick={() => {
                  setConfirmRow(editing);
                  setEditing(null);
                }}>Delete</button>
              </div>
            </section>
          )}

          {confirmRow && (
            <section key={confirmRow.id} className="tp-form" aria-label="Delete payment">
              <p><strong>Delete payment?</strong></p>
              <p className="muted">{DELETE_NOTE}</p>
              {actionError && <p role="alert" className="tp-error">{actionError}</p>}
              <div className="tp-row">
                <button type="button" className="btn btn-primary" disabled={busy} onClick={confirmDelete}>Delete payment</button>
                <button
                  type="button"
                  className="btn" autoFocus
                  onClick={() => {
                    const { id } = confirmRow;
                    setConfirmRow(null);
                    document.getElementById(`tp-delete-${id}`)?.focus();
                  }}
                >
                  Keep payment
                </button>
              </div>
            </section>
          )}

          {actionError && !confirmRow && <p role="alert" className="tp-error">{actionError}</p>}

          <details className="tp-quarters">
            <summary>Totals by quarter</summary>
            <table>
              <caption>Federal and State are kept apart</caption>
              <thead>
                <tr>
                  <th scope="col">Quarter</th>
                  <th scope="col" className="num">IRS (federal)</th>
                  <th scope="col" className="num">State</th>
                </tr>
              </thead>
              <tbody>
                {overview.quarters.map((q) => (
                  <tr key={q.quarter}>
                    <td data-label="Quarter">Q{q.quarter}</td>
                    <td data-label="IRS (federal)" className="num">{usd(q.federal)}</td>
                    <td data-label="State" className="num">{usd(q.state)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </details>

          <div className="tp-row">
            <button type="button" className="btn" onClick={exportCsv}>Export payments</button>
          </div>
          <p className="muted">
            Exports carry: tax year {year}, {BOOKS_LABEL[booksKind ?? ''] ?? 'your'} books, &quot;entered by you, not calculated&quot;.
          </p>

          <button type="button" className="btn" aria-expanded={addOpen} onClick={() => setAddOpen((open) => !open)}>
            Add payment
          </button>

          {addOpen && (
            <section className="tp-form" aria-label="New payment">
              <div className="tp-fields">
                <label className="tp-field">
                  Who it is for
                  <select value={draft.who} onChange={(e) => updateDraft({ who: e.target.value })}>
                    <option value="">Choose one</option>
                    {whoOptions(booksKind).map(([value, label]) => (
                      <option key={value} value={value}>{label}</option>
                    ))}
                  </select>
                </label>

                {draft.who === 'shareholder' && (
                  <label className="tp-field">
                    Which shareholder
                    <select value={draft.shareholderId} onChange={(e) => updateDraft({ shareholderId: e.target.value })}>
                      <option value="">Choose one</option>
                      {overview.shareholders.map((s) => (
                        <option key={s.id} value={s.id}>{s.name}</option>
                      ))}
                    </select>
                  </label>
                )}

                <label className="tp-field">
                  Paid to
                  <select value={draft.paidTo} onChange={(e) => updateDraft({ paidTo: e.target.value as Draft['paidTo'] })}>
                    <option value="">Choose one</option>
                    <option value="federal">IRS (federal)</option>
                    <option value="state">State</option>
                  </select>
                </label>

                {draft.paidTo === 'state' && (
                  <label className="tp-field">
                    State name
                    <input type="text" value={draft.stateName} onChange={(e) => updateDraft({ stateName: e.target.value })} />
                  </label>
                )}

                {draft.who === 'company' && draft.paidTo === 'federal' && (
                  <label className="tp-field">
                    Company federal tax account
                    <select value={draft.companyAccountId} onChange={(e) => updateDraft({ companyAccountId: e.target.value })}>
                      <option value="">Choose one</option>
                      {federalAccounts.map((a) => (
                        <option key={a.accountId} value={a.accountId}>{accountName(a)}</option>
                      ))}
                    </select>
                  </label>
                )}

                {draft.who === 'company' && draft.paidTo === 'state' && (
                  <label className="tp-field">
                    Company state tax account
                    <select value={draft.companyAccountId} onChange={(e) => updateDraft({ companyAccountId: e.target.value })}>
                      <option value="">Choose one</option>
                      {stateAccounts.map((a) => (
                        <option key={a.accountId} value={a.accountId}>{accountName(a)}</option>
                      ))}
                    </select>
                  </label>
                )}

                <label className="tp-field">
                  Payment type
                  <select value={draft.type} onChange={(e) => updateDraft({ type: e.target.value })}>
                    <option value="estimated">Estimated payment</option>
                    <option value="overpayment">Overpayment applied</option>
                    <option value="extension">Extension payment</option>
                  </select>
                </label>

                <label className="tp-field">
                  Quarter it counts toward
                  <select
                    value={draft.type === 'extension' ? 'none' : draft.quarter}
                    disabled={draft.type === 'extension'}
                    onChange={(e) => updateDraft({ quarter: e.target.value })}
                  >
                    <option value="">Choose one</option>
                    {quarterOptions}
                  </select>
                </label>

                <label className="tp-field">
                  Date paid
                  <input
                    type="date"
                    value={draft.datePaid}
                    aria-invalid={dateError ? true : undefined}
                    onChange={(e) => updateDraft({ datePaid: e.target.value })}
                  />
                  {dateError && <span role="alert" className="tp-error">{dateError}</span>}
                </label>

                <label className="tp-field">
                  Amount ($)
                  <input
                    type="text"
                    inputMode="decimal"
                    value={draft.amount}
                    aria-invalid={amountError ? true : undefined}
                    onChange={(e) => updateDraft({ amount: e.target.value })}
                  />
                  {amountError && <span role="alert" className="tp-error">{amountError}</span>}
                </label>

                <label className="tp-field">
                  Confirmation number
                  <input type="text" value={draft.confirmation} onChange={(e) => updateDraft({ confirmation: e.target.value })} />
                </label>

                <label className="tp-field">
                  Paid from
                  <select value={draft.paidFrom} onChange={(e) => updateDraft({ paidFrom: e.target.value, entry: null })}>
                    <option value="">Choose one</option>
                    {bankAccounts.map((a) => (
                      <option key={a.accountId} value={a.accountId}>{a.name}</option>
                    ))}
                    <option value="personal">Personal account</option>
                  </select>
                </label>
              </div>

              {draft.who === 'shareholder' && (
                <div className="tp-row">
                  <label className="tp-field">
                    Add shareholder name
                    <input type="text" value={newShareholder} onChange={(e) => setNewShareholder(e.target.value)} />
                  </label>
                  <button type="button" className="btn" disabled={busy || !newShareholder.trim()} onClick={saveNewShareholder}>
                    Add shareholder
                  </button>
                </div>
              )}

              {helpLine && <p className="muted">{helpLine}</p>}

              {booksKind === HOUSEHOLD ? (
                <fieldset className="tp-entry">
                  <legend>Entry already in books</legend>
                  <label className="tp-check">
                    <input
                      type="checkbox"
                      checked={draft.entry?.mode === 'existing'}
                      onChange={(e) => updateDraft({ entry: e.target.checked ? { mode: 'existing', entryId: '' } : null })}
                    />
                    Use an entry already in books
                  </label>
                  {draft.entry?.mode === 'existing' && (
                    <CandidateSelect
                      query={query}
                      value={draft.entry.entryId}
                      onChange={(entryId) => updateDraft({ entry: { mode: 'existing', entryId } })}
                    />
                  )}
                </fieldset>
              ) : (
                posts && (
                  <EntryChoice value={draft.entry} onChange={(entry) => updateDraft({ entry })} query={query} />
                )
              )}

              {formError && <p role="alert" className="tp-error">{formError}</p>}
              {dupLine && formError && (
                <DuplicateChoice
                  key={dupLine.id}
                  matched={dupLine.matched}
                  busy={busy}
                  onUse={() => saveDraft({ entry: { mode: 'existing', entryId: dupLine.id } })}
                  onDifferent={() => {
                    const ids = [...confirmedLines, dupLine.id];
                    setConfirmedLines(ids);
                    saveDraft({ entry: { mode: 'new' }, differentFromLineIds: ids });
                  }}
                />
              )}

              <div className="tp-row">
                <button type="button" className="btn btn-primary" disabled={busy} onClick={() => saveDraft()}>Save payment</button>
                <button type="button" className="btn" disabled={busy} onClick={() => fileInput.current?.click()}>
                  Attach confirmation
                </button>
                <input
                  ref={fileInput}
                  type="file"
                  hidden
                  aria-label="Confirmation file"
                  onChange={(e: ChangeEvent<HTMLInputElement>) => {
                    void attach(e.target.files);
                    e.target.value = '';
                  }}
                />
              </div>
            </section>
          )}
        </section>
      )}
    </div>
  );
}
