import { useEffect, useState } from 'react';
import type { Route } from '../../shared/route';
import {
  discardBatch,
  errorText,
  importBatch,
  listBalances,
  listBatches,
  listRows,
  startingBalance,
  matchRow,
  postRow,
  unmatchRow,
  previewLayout,
  type AccountBalance,
  type ImportBatch,
  type LayoutPreview,
  type ProfileColumns,
  type RowEnvelope,
  type StagedRow,
} from './api';
import { listVendorRefs, vendorMatchesPayee, type VendorRef } from '../../shared/vendors';

import './imports.css';

/** One line of a split: the category and the amount as typed. */
interface SplitDraft {
  categoryAccountId: string;
  amount: string;
}

type BatchState = 'queued' | 'staged' | 'failed';
type RowState = 'pending' | 'duplicate' | 'posted' | 'discarded' | 'other';

function batchState(status: number | string): BatchState {
  if (status === 1 || status === 'Staged') return 'staged';
  if (status === 2 || status === 'Failed') return 'failed';
  return 'queued';
}

function rowState(status: number | string): RowState {
  if (status === 1 || status === 'Duplicate') return 'duplicate';
  if (status === 2 || status === 'Posted') return 'posted';
  if (status === 3 || status === 'Discarded') return 'discarded';
  if (status === 0 || status === 'Pending') return 'pending';
  return 'other';
}

const BATCH_WORDS: Record<BatchState, string> = { queued: 'not read yet', staged: 'ready to sort', failed: 'could not be read' };

/** The direction the server sends for a preview row, in words a person reads. */
const DIRECTIONS: Record<string, string> = { MoneyIn: 'money in', MoneyOut: 'money out' };

/** A preview row's direction as words. An unknown code adds no words rather than showing the code. */
function directionWords(direction: string): string {
  return DIRECTIONS[direction] ?? '';
}

function extLabel(extension: string): string {
  return extension.replace('.', '').toUpperCase() || 'FILE';
}

function isCsv(extension: string): boolean {
  return extension.toLowerCase() === '.csv' || extension.toLowerCase() === 'csv';
}

/** Dollars typed by a person, as whole cents. Null unless it is a plain amount with at most two decimals. */
function parseCents(text: string): number | null {
  const trimmed = text.trim();
  return /^\d+(\.\d{1,2})?$/.test(trimmed) ? Math.round(Number(trimmed) * 100) : null;
}

function toCents(value: number): number {
  return Math.round(value * 100);
}

function fromCents(cents: number): number {
  return cents / 100;
}

function money(value: number): string {
  return (value < 0 ? '-' : '') + Math.abs(value).toFixed(2);
}

function Problem({ message, routes }: { message: string; routes: readonly Route[] }) {
  const step2 = routes.find((route) => route.path === '/vault');
  return (
    <p role="alert" className="imports-error">
      {message}{' '}
      {message.includes('Unlock the books first.') && (
        step2 ? <a href={`#${step2.path}`}>Go to {step2.label}</a> : 'Use the next screen on the path above.'
      )}
    </p>
  );
}

export function SortScreen({ routes }: { routes: readonly Route[] }) {
  const [batches, setBatches] = useState<ImportBatch[] | null>(null);
  const [accounts, setAccounts] = useState<AccountBalance[]>([]);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [openId, setOpenId] = useState<string | null>(null);
  const [rows, setRows] = useState<RowEnvelope[] | null>(null);
  const [rowsError, setRowsError] = useState<string | null>(null);
  const [categories, setCategories] = useState<Record<string, string>>({});
  const [anyway, setAnyway] = useState<Record<string, boolean>>({});
  const [reviewed, setReviewed] = useState<Record<string, boolean>>({});
  const [vendors, setVendors] = useState<VendorRef[]>([]);
  const [vendorPick, setVendorPick] = useState<Record<string, string>>({});
  const [rowError, setRowError] = useState<Record<string, string>>({});
  const [splits, setSplits] = useState<Record<string, SplitDraft[]>>({});
  const [twice, setTwice] = useState<Record<string, boolean>>({});
  const [postedLocal, setPostedLocal] = useState<Record<string, boolean>>({});
  const [bankName, setBankName] = useState('');
  const [bankAccountId, setBankAccountId] = useState('');
  const [dateCol, setDateCol] = useState('date');
  const [descriptionCol, setDescriptionCol] = useState('description');
  const [amountCol, setAmountCol] = useState('amount');
  const [debitCol, setDebitCol] = useState('debit');
  const [creditCol, setCreditCol] = useState('credit');
  const [sides, setSides] = useState(false);
  const [moneyOut, setMoneyOut] = useState<'minus' | 'plus'>('minus');
  const [preview, setPreview] = useState<LayoutPreview | null>(null);
  const [previewOk, setPreviewOk] = useState(false);
  const [layoutError, setLayoutError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [bulkCategory, setBulkCategory] = useState('');
  const [posting, setPosting] = useState(false);
  const [postAllNote, setPostAllNote] = useState('');
  const [confirmAll, setConfirmAll] = useState(false);
  const [startBalance, setStartBalance] = useState<number | null>(null);
  const [broughtIn, setBroughtIn] = useState(false);
  const [confirmDiscard, setConfirmDiscard] = useState(false);
  const [discarded, setDiscarded] = useState(false);
  const [discardError, setDiscardError] = useState<string | null>(null);

  const vendorsRoute = routes.find((route) => route.path === '/vendors');
  const openBatch = batches?.find((batch) => batch.id === openId) ?? null;

  /** The vendor whose name matches the row's payee text, whole words only. Money-in rows never get one. */
  const suggestedVendorId = (row: StagedRow): string | null => {
    if (Number(row.amount) > 0) return null;
    return vendors.find((vendor) => vendorMatchesPayee(vendor.name, row.description))?.id ?? null;
  };

  useEffect(() => {
    let active = true;
    Promise.all([listBatches(), listBalances(), listVendorRefs().catch(() => [] as VendorRef[])])
      .then(([nextBatches, nextAccounts, nextVendors]) => {
        if (!active) return;
        setBatches(nextBatches);
        setAccounts(nextAccounts);
        setVendors(nextVendors);
      })
      .catch((error: unknown) => {
        if (active) setLoadError(errorText(error));
      });
    return () => {
      active = false;
    };
  }, []);

  // With no balance column, the estimate starts from what the account register held before the first line.
  useEffect(() => {
    const needsEstimate = (rows ?? []).some((item) => item.row.balance == null);
    const account = rows?.[0]?.row.bankAccountId;
    if (!needsEstimate || !account) return undefined;
    let active = true;
    const first = (rows ?? []).map((item) => String(item.row.date).slice(0, 10)).sort()[0];
    startingBalance(account, first)
      .then((value) => {
        if (active) setStartBalance(value);
      })
      .catch(() => {
        // The column then stays blank: a balance counted from zero would be wrong.
        if (active) setStartBalance(null);
      });
    return () => {
      active = false;
    };
  }, [rows]);

  const clearPreview = () => {
    setPreviewOk(false);
    setPreview(null);
  };

  const loadRows = async (batchId: string) => {
    try {
      const next = await listRows(batchId);
      setRows(next);
      setRowsError(null);
      const initial: Record<string, string> = {};
      for (const item of next) {
        if (item.suggestedCategoryAccountId) initial[item.row.id] = item.suggestedCategoryAccountId;
      }
      setCategories(initial);
    } catch (error) {
      setRowsError(errorText(error));
    }
  };

  const open = async (batch: ImportBatch) => {
    setOpenId(batch.id);
    setRows(null);
    setRowsError(null);
    clearPreview();
    setLayoutError(null);
    setBroughtIn(false);
    setConfirmDiscard(false);
    setDiscarded(false);
    setDiscardError(null);
    setPostedLocal({});
    setRowError({});
    setAnyway({});
    setReviewed({});
    setVendorPick({});
    setBulkCategory('');
    setPostAllNote('');
    setStartBalance(null);
    if (batchState(batch.status) === 'staged') await loadRows(batch.id);
  };

  const columns = (): ProfileColumns => {
    const signed = !sides;
    return {
      date: dateCol,
      description: descriptionCol,
      amount: signed ? amountCol : null,
      debit: signed ? null : debitCol,
      credit: signed ? null : creditCol,
      balance: 'balance',
      dateFormat: null,
      amountLayout: signed ? (moneyOut === 'plus' ? 'SignedReversed' : 'Signed') : 'DebitCredit',
      debitsCarryMinus: signed ? false : moneyOut === 'minus',
    };
  };

  const runPreview = async () => {
    if (!openId) return;
    setBusy(true);
    setLayoutError(null);
    clearPreview();
    try {
      const result = await previewLayout(openId);
      // The preview rows come from the layout the server read, so the controls must match it,
      // or the import would use a different sign than the rows the user just approved.
      const read = result.layout;
      if (read.amountLayout === 'DebitCredit') {
        setSides(true);
        setMoneyOut(read.debitsCarryMinus ? 'minus' : 'plus');
      } else if (read.amountLayout === 'Signed' || read.amountLayout === 'SignedReversed') {
        setSides(false);
        setMoneyOut(read.amountLayout === 'SignedReversed' ? 'plus' : 'minus');
      }
      setPreview(result);
      if (result.balanceCheck === 'Failed') {
        setLayoutError('The balance column does not add up with this layout, so nothing was imported. Check that this is the right file and the right account.');
      } else {
        setPreviewOk(true);
      }
    } catch (error) {
      setLayoutError(errorText(error));
    } finally {
      setBusy(false);
    }
  };

  const remember = async () => {
    if (!openId || !previewOk) return;
    setBusy(true);
    setLayoutError(null);
    const mapped = columns();
    const layout = { amountLayout: mapped.amountLayout, debitsCarryMinus: mapped.debitsCarryMinus };
    try {
      await importBatch(openId, { bankAccountId, bankName, layout });
      setBroughtIn(true);
      await loadRows(openId);
    } catch (error) {
      setLayoutError(errorText(error));
    } finally {
      setBusy(false);
    }
  };

  const post = async (row: StagedRow): Promise<boolean> => {
    const lines = splits[row.id];
    const category = lines ? lines[0]?.categoryAccountId : categories[row.id];
    if (!category) return false;
    const duplicate = rowState(row.status) === 'duplicate';
    const needsReview = row.isExperimental || row.balanceCheckFailed;
    try {
      await postRow(row.id, {
        categoryAccountId: category,
        allowDuplicate: duplicate && Boolean(anyway[row.id]),
        reviewed: needsReview && Boolean(reviewed[row.id]),
        vendorId: Number(row.amount) > 0 ? null : vendorPick[row.id] ?? suggestedVendorId(row),
        ...(lines ? { splitLines: lines.map((line) => ({ categoryAccountId: line.categoryAccountId, amount: fromCents(parseCents(line.amount) ?? 0) })) } : {}),
        ...(twice[row.id] ? { allowSecondTransfer: true } : {}),
      });
      setPostedLocal((current) => ({ ...current, [row.id]: true }));
      closeSplit(row.id);
      setRowError((current) => ({ ...current, [row.id]: '' }));
      return true;
    } catch (error) {
      setRowError((current) => ({ ...current, [row.id]: errorText(error) }));
      return false;
    }
  };

  const match = async (rowId: string, entryId: string) => {
    try {
      await matchRow(rowId, entryId);
      setPostedLocal((current) => ({ ...current, [rowId]: true }));
      setRowError((current) => ({ ...current, [rowId]: '' }));
    } catch (error) {
      setRowError((current) => ({ ...current, [rowId]: errorText(error) }));
    }
  };

  const unmatch = async (rowId: string, otherRowId: string) => {
    if (!openId) return;
    try {
      await unmatchRow(rowId, otherRowId);
      await loadRows(openId);
    } catch (error) {
      setRowError((current) => ({ ...current, [rowId]: errorText(error) }));
    }
  };

  const openSplit = (row: StagedRow) => {
    setSplits((current) => ({
      ...current,
      [row.id]: [{ categoryAccountId: categories[row.id] ?? '', amount: Math.abs(Number(row.amount)).toFixed(2) }],
    }));
  };

  const closeSplit = (rowId: string) => {
    setSplits((current) => {
      const next = { ...current };
      delete next[rowId];
      return next;
    });
  };

  const editSplit = (rowId: string, index: number, patch: Partial<SplitDraft>) => {
    setSplits((current) => ({
      ...current,
      [rowId]: (current[rowId] ?? []).map((line, lineIndex) => (lineIndex === index ? { ...line, ...patch } : line)),
    }));
  };

  const addSplitLine = (rowId: string) => {
    setSplits((current) => ({ ...current, [rowId]: [...(current[rowId] ?? []), { categoryAccountId: '', amount: '' }] }));
  };

  const discard = async () => {
    if (!openId) return;
    setDiscardError(null);
    try {
      await discardBatch(openId);
      setDiscarded(true);
      setConfirmDiscard(false);
    } catch (error) {
      setDiscardError(errorText(error));
    }
  };

  const showLayout = openBatch !== null && isCsv(openBatch.extension)
    && batchState(openBatch.status) !== 'staged' && !broughtIn;
  const staged = (openBatch !== null && batchState(openBatch.status) === 'staged') || broughtIn;
  const anyPosted = (rows ?? []).some((item) => postedLocal[item.row.id] || rowState(item.row.status) === 'posted');

  const waiting = (rows ?? []).filter((item) => {
    const state = rowState(item.row.status);
    return !postedLocal[item.row.id] && (state === 'pending' || state === 'duplicate');
  });
  // Post all takes only the plain lines. Anything that asks a question waits for a person.
  const ready = waiting.filter(
    (item) =>
      rowState(item.row.status) === 'pending' &&
      Boolean(categories[item.row.id]) &&
      !splits[item.row.id] &&
      !item.pairRowId &&
      !item.bookedEntryId &&
      item.canPost !== false &&
      (!(item.row.isExperimental || item.row.balanceCheckFailed) || Boolean(reviewed[item.row.id])),
  );

  const readyOut = ready.reduce((sum, item) => sum + (Number(item.row.amount) < 0 ? -Number(item.row.amount) : 0), 0);
  const readyIn = ready.reduce((sum, item) => sum + (Number(item.row.amount) > 0 ? Number(item.row.amount) : 0), 0);

  const postAll = async () => {
    setConfirmAll(false);
    setPosting(true);
    setPostAllNote('');
    let done = 0;
    for (const item of ready) {
      if (await post(item.row)) done += 1;
    }
    const failed = ready.length - done;
    const skipped = waiting.length - ready.length;
    setPostAllNote(
      `Posted ${done}.` +
        (failed > 0 ? ` ${failed} could not post; the reason is on the line.` : '') +
        (skipped > 0 ? ` ${skipped} still ${skipped === 1 ? 'needs' : 'need'} you.` : ''),
    );
    setPosting(false);
  };

  const applyBulk = () => {
    setCategories((current) => {
      const next = { ...current };
      for (const item of waiting) {
        // Money in is never swept into an expense category; each deposit is picked by hand.
        if (!next[item.row.id] && Number(item.row.amount) < 0) next[item.row.id] = bulkCategory;
      }
      return next;
    });
  };

  // A card or loan statement shows what you owe, which is the ledger's signed balance turned around.
  const owes = accounts.find((account) => account.accountId === rows?.[0]?.row.bankAccountId)?.code.startsWith('2') ?? false;
  const estimated = (rows ?? []).some((item) => item.row.balance == null);
  let running = startBalance ?? 0;
  const view = (rows ?? []).map((item) => {
    // A duplicate or discarded line adds no new money.
    const state = rowState(item.row.status);
    if (state !== 'duplicate' && state !== 'discarded') running += Number(item.row.amount);
    const estimate = startBalance === null ? null : owes ? -running : running;
    return { item, balance: item.row.balance == null ? estimate : Number(item.row.balance) };
  });
  const dates = (rows ?? []).map((item) => String(item.row.date).slice(0, 10)).sort();
  const total = (rows ?? []).reduce((sum, item) => sum + Number(item.row.amount), 0);

  return (
    <section className="imports" aria-labelledby="imports-heading">
      <h2 id="imports-heading">Sort and post</h2>
      <p>
        Pick a category for each row, then post it. Each post makes one balanced entry, so your CPA sees both sides.
        If a line paid a contractor, pick the vendor too, so the 1099 summary counts it.
      </p>

      {loadError && <Problem message={loadError} routes={routes} />}
      {!loadError && batches === null && <p>Loading the batches…</p>}
      {batches && batches.length === 0 && (
        <p>No batches are waiting. Bring your papers in on step 3, then come back here.</p>
      )}

      {batches && batches.length > 0 && (
        <ul className="imports-batches">
          {batches.map((batch) => (
            <li key={batch.id}>
              <span>
                {extLabel(batch.extension)}, {BATCH_WORDS[batchState(batch.status)]}
                {batch.createdAtUtc ? `, added ${batch.createdAtUtc.slice(0, 10)}` : ''}
              </span>
              <button type="button" onClick={() => void open(batch)}>Open {extLabel(batch.extension)} batch</button>
              {batch.failureReason && <Problem message={batch.failureReason} routes={routes} />}
            </li>
          ))}
        </ul>
      )}

      {showLayout && openBatch && (
        <form
          className="imports-box"
          aria-labelledby="layout-heading"
          onSubmit={(event) => {
            event.preventDefault();
            void remember();
          }}
        >
          <h3 id="layout-heading">This bank's file layout is new</h3>
          <div className="imports-field">
            <label htmlFor="bank-name">Bank name</label>
            <input id="bank-name" type="text" value={bankName} onChange={(event) => { setBankName(event.target.value); clearPreview(); }} />
          </div>
          <div className="imports-field">
            <label htmlFor="bank-account">Bank account</label>
            <select id="bank-account" value={bankAccountId} onChange={(event) => { setBankAccountId(event.target.value); clearPreview(); }}>
              <option value="">Choose the bank account</option>
              {accounts.map((account) => (
                <option key={account.accountId} value={account.accountId}>{account.code} {account.name}</option>
              ))}
            </select>
          </div>
          <div className="imports-field">
            <label htmlFor="col-date">Date column</label>
            <input id="col-date" type="text" value={dateCol} onChange={(event) => { setDateCol(event.target.value); clearPreview(); }} />
          </div>
          <div className="imports-field">
            <label htmlFor="col-description">Description column</label>
            <input id="col-description" type="text" value={descriptionCol} onChange={(event) => { setDescriptionCol(event.target.value); clearPreview(); }} />
          </div>
          {sides ? (
            <>
              <div className="imports-field">
                <label htmlFor="col-debit">Debit column</label>
                <input id="col-debit" type="text" value={debitCol} onChange={(event) => { setDebitCol(event.target.value); clearPreview(); }} />
              </div>
              <div className="imports-field">
                <label htmlFor="col-credit">Credit column</label>
                <input id="col-credit" type="text" value={creditCol} onChange={(event) => { setCreditCol(event.target.value); clearPreview(); }} />
              </div>
            </>
          ) : (
            <div className="imports-field">
              <label htmlFor="col-amount">Amount column</label>
              <input id="col-amount" type="text" value={amountCol} onChange={(event) => { setAmountCol(event.target.value); clearPreview(); }} />
            </div>
          )}
          <label>
            <input type="checkbox" checked={sides} onChange={(event) => { setSides(event.target.checked); clearPreview(); }} />
            Separate debit and credit columns
          </label>
          <div className="imports-field">
            <label htmlFor="money-out">Money out shows as</label>
            <select id="money-out" value={moneyOut} onChange={(event) => { setMoneyOut(event.target.value === 'plus' ? 'plus' : 'minus'); clearPreview(); }}>
              <option value="minus">A minus sign</option>
              <option value="plus">A plus sign</option>
            </select>
          </div>
          {preview && (
            <ul className="imports-preview" aria-label="Layout preview">
              {preview.rows.map((row, index) => (
                <li key={`${row.date}-${index}`}>
                  {row.date} {row.description}
                  {directionWords(row.direction) ? ` ${directionWords(row.direction)}` : ''} {money(row.amount)}
                </li>
              ))}
              {preview.rows.length === 0 && <li>The preview came back with no rows to show.</li>}
            </ul>
          )}
          {layoutError && <Problem message={layoutError} routes={routes} />}
          <div className="imports-bar">
            <button type="button" className="imports-quiet" disabled={busy || bankName.trim() === '' || bankAccountId === ''} onClick={() => void runPreview()}>
              Preview the layout
            </button>
            <button type="submit" disabled={!previewOk || busy || bankName.trim() === '' || bankAccountId === ''}>
              Looks right, import it
            </button>
          </div>
        </form>
      )}

      {rowsError && <Problem message={rowsError} routes={routes} />}

      {rows && rows.length > 0 && (
        <p className="imports-note">
          {rows.length} lines, {dates[0]} to {dates[dates.length - 1]}. {rows.length - waiting.length} done, {waiting.length} waiting.
        </p>
      )}

      {rows && waiting.length > 0 && (
        <div className="imports-bar">
          <label htmlFor="bulk-category">Category for every money-out line without one</label>
          <select id="bulk-category" value={bulkCategory} onChange={(event) => setBulkCategory(event.target.value)}>
            <option value="">Choose a category</option>
            {accounts.map((account) => (
              <option key={account.accountId} value={account.accountId}>{account.code} {account.name}</option>
            ))}
          </select>
          <button type="button" className="imports-quiet" disabled={!bulkCategory} onClick={applyBulk}>Apply</button>
          <button type="button" disabled={ready.length === 0 || posting} onClick={() => setConfirmAll(true)}>
            Post all ready ({ready.length})
          </button>
        </div>
      )}
      {confirmAll && ready.length > 0 && (
        <div className="imports-bar" role="group" aria-label="Confirm post all">
          <span>
            Post {ready.length} {ready.length === 1 ? 'line' : 'lines'}: money out {money(readyOut)}, money in {money(readyIn)}. Posted entries can't be edited.
          </span>
          <button type="button" onClick={() => void postAll()}>Yes, post them</button>
          <button type="button" className="imports-quiet" onClick={() => setConfirmAll(false)}>Cancel</button>
        </div>
      )}
      {postAllNote && <p role="status">{postAllNote}</p>}

      {rows && (
        <table className="imports-table">
          <caption className="imports-note">Statement lines</caption>
          <thead>
            <tr>
              <th scope="col">Date</th>
              <th scope="col">Description, masked</th>
              <th scope="col">Category</th>
              <th scope="col">Vendor (for 1099)</th>
              <th scope="col">Amount</th>
              <th scope="col">{estimated ? 'Balance, estimated' : 'Balance'}</th>
              <th scope="col">Action</th>
            </tr>
          </thead>
          <tbody>
            {view.map(({ item, balance }) => {
              const row = item.row;
              const state = rowState(row.status);
              const posted = Boolean(postedLocal[row.id]) || state === 'posted';
              const duplicate = state === 'duplicate';
              const needsReview = row.isExperimental || row.balanceCheckFailed;
              const category = categories[row.id] ?? '';
              const lines = splits[row.id];
              const leftCents = lines
                ? toCents(Math.abs(Number(row.amount))) - lines.reduce((sum, line) => sum + (parseCents(line.amount) ?? 0), 0)
                : 0;
              const splitReady = lines
                ? leftCents === 0 && lines.every((line) => line.categoryAccountId !== '' && (parseCents(line.amount) ?? 0) > 0)
                : false;
              const other = item.pairRowId ? (rows ?? []).find((candidate) => candidate.row.id === item.pairRowId)?.row : undefined;
              const blocked = lines
                ? !splitReady || (duplicate && !anyway[row.id]) || (needsReview && !reviewed[row.id])
                : !category || (duplicate && !anyway[row.id]) || (needsReview && !reviewed[row.id]);
              const categoryName = accounts.find((account) => account.accountId === category)?.name;
              return (
                <tr key={row.id}>
                  <td>{String(row.date).slice(0, 10)}</td>
                  <td>
                    {row.description}
                    {duplicate && <div className="imports-dup">Looks like a line from an earlier import</div>}
                    {item.label ? <div className="imports-dup">{item.label}</div> : null}
                    {(item.splitLines?.length ?? 0) > 0 && item.canPost === false ? (
                      <div className="imports-dup">Split this row</div>
                    ) : null}
                  </td>
                  <td>
                    {lines ? (
                      <div>
                        {lines.map((line, index) => (
                          <div key={index} className="imports-split-line">
                            <select
                              aria-label={`Split line ${index + 1} category for row ${row.rowNumber}`}
                              value={line.categoryAccountId}
                              onChange={(event) => editSplit(row.id, index, { categoryAccountId: event.target.value })}
                            >
                              <option value="">Choose a category</option>
                              {accounts.map((account) => (
                                <option key={account.accountId} value={account.accountId}>{account.code} {account.name}</option>
                              ))}
                            </select>
                            <input
                              type="text"
                              inputMode="decimal"
                              aria-label={`Split line ${index + 1} amount for row ${row.rowNumber}`}
                              value={line.amount}
                              onChange={(event) => editSplit(row.id, index, { amount: event.target.value })}
                            />
                          </div>
                        ))}
                        <button type="button" className="imports-quiet" onClick={() => addSplitLine(row.id)}>Add a split line</button>
                        <p className="imports-note">Left to split: {money(fromCents(leftCents))}</p>
                      </div>
                    ) : posted ? (categoryName ?? '-') : (
                      <select
                        aria-label={`Category for row ${row.rowNumber}`}
                        value={category}
                        onChange={(event) => setCategories((current) => ({ ...current, [row.id]: event.target.value }))}
                      >
                        <option value="">Choose a category</option>
                        {accounts.map((account) => (
                          <option key={account.accountId} value={account.accountId}>{account.code} {account.name}</option>
                        ))}
                      </select>
                    )}
                  </td>
                  <td>
                    {posted ? (
                      vendors.find((vendor) => vendor.id === (vendorPick[row.id] ?? suggestedVendorId(row)))?.name ?? 'None'
                    ) : Number(row.amount) > 0 ? (
                      <span className="imports-note">Money in, no vendor</span>
                    ) : (
                      <select
                        aria-label={`Vendor for row ${row.rowNumber}`}
                        value={vendorPick[row.id] ?? suggestedVendorId(row) ?? ''}
                        onChange={(event) => setVendorPick((current) => ({ ...current, [row.id]: event.target.value }))}
                      >
                        <option value="">None</option>
                        {vendors.map((vendor) => (
                          <option key={vendor.id} value={vendor.id}>{vendor.name}</option>
                        ))}
                      </select>
                    )}
                  </td>
                  <td className="num">{money(Number(row.amount))}</td>
                  <td className="num">{balance === null ? '-' : money(balance)}</td>
                  <td>
                    {posted ? 'Posted' : item.bookedEntryId ? (
                      <>
                        <div className="imports-dup">Already in your books from the other account</div>
                        <button type="button" aria-label={`Match row ${row.rowNumber}`} onClick={() => void match(row.id, item.bookedEntryId as string)}>
                          Match to that entry
                        </button>
                        {rowError[row.id] && <Problem message={rowError[row.id]} routes={routes} />}
                      </>
                    ) : item.pairRowId ? (
                      <>
                        <div className="imports-dup">
                          {other ? `Matched with row ${other.rowNumber}, ${other.description}` : 'Matched with a row in another batch'}
                        </div>
                        <button type="button" onClick={() => void unmatch(row.id, item.pairRowId as string)}>{`Unmatch row ${row.rowNumber}`}</button>
                        {rowError[row.id] && <Problem message={rowError[row.id]} routes={routes} />}
                      </>
                    ) : (
                      <>
                        {rowError[row.id]?.includes('already has a posted row') && (
                          <label>
                            <input
                              type="checkbox"
                              checked={Boolean(twice[row.id])}
                              onChange={(event) => setTwice((current) => ({ ...current, [row.id]: event.target.checked }))}
                            />
                            These are two different payments
                          </label>
                        )}
                        {duplicate && (
                          <label>
                            <input
                              type="checkbox"
                              aria-label={`Post anyway for row ${row.rowNumber}`}
                              checked={Boolean(anyway[row.id])}
                              onChange={(event) => setAnyway((current) => ({ ...current, [row.id]: event.target.checked }))}
                            />
                            Post anyway
                          </label>
                        )}
                        {needsReview && (
                          <label>
                            <input
                              type="checkbox"
                              aria-label={`I reviewed row ${row.rowNumber}`}
                              checked={Boolean(reviewed[row.id])}
                              onChange={(event) => setReviewed((current) => ({ ...current, [row.id]: event.target.checked }))}
                            />
                            I reviewed this row
                          </label>
                        )}
                        {lines ? (
                          <button type="button" className="imports-quiet" onClick={() => closeSplit(row.id)}>Cancel the split</button>
                        ) : (
                          <button type="button" className="imports-quiet" aria-label={`Split row ${row.rowNumber}`} onClick={() => openSplit(row)}>Split</button>
                        )}
                        <button type="button" aria-label={`Post row ${row.rowNumber}`} disabled={blocked} onClick={() => void post(row)}>
                          Post
                        </button>
                        {rowError[row.id] && <Problem message={rowError[row.id]} routes={routes} />}
                      </>
                    )}
                  </td>
                </tr>
              );
            })}
          </tbody>
          <tfoot>
            <tr>
              <td colSpan={4}>Showing {rows.length} of {rows.length} rows</td>
              <td className="num">{money(total)}</td>
              <td />
              <td />
            </tr>
          </tfoot>
        </table>
      )}

      {staged && rows && !anyPosted && !discarded && (
        confirmDiscard ? (
          <div className="imports-bar">
            <p>Discard this batch? The rows stay on record, and you can import the file again.</p>
            <button type="button" onClick={() => void discard()}>Discard the batch</button>
            <button type="button" className="imports-quiet" onClick={() => setConfirmDiscard(false)}>Keep it</button>
          </div>
        ) : (
          <button type="button" className="imports-quiet" onClick={() => setConfirmDiscard(true)}>Discard this batch</button>
        )
      )}
      {discarded && <p>This batch was discarded. You can import the file again.</p>}
      {discardError && <Problem message={discardError} routes={routes} />}

      <p className="imports-note">A posted entry can't be edited. A correction adds a reversing entry, so the history stays whole.</p>
      <button
        type="button"
        onClick={() => {
          window.location.hash = `#${vendorsRoute?.path ?? '/vendors'}`;
        }}
      >
        Next: 1099 vendors
      </button>
    </section>
  );
}
