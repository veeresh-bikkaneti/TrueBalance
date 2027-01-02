import { useEffect, useState } from 'react';
import type { Route } from '../../shared/route';
import {
  fromCents,
  leftToSplitCents,
  money,
  parseCents,
  splitsAddUp,
  toCents,
  type SplitDraft,
} from '../../shared/splits';
import { filterBankOrCardAccounts } from '../../shared/accounts';
import { ExamplePanel } from '../../shared/ExamplePanel';
import { BANK_EXAMPLE } from '../../shared/examplePanelData';
import { batchCaption, batchState } from '../../shared/inboxRule';
import { useBookTaxYear } from '../../shared/useBookTaxYear';
import { yearOutsideBookYear } from '../../shared/postYear';
import {
  discardBatch,
  errorText,
  importBatch,
  listAccounts,
  listBatches,
  listRows,
  startingBalance,
  matchRow,
  postRow,
  unmatchRow,
  previewLayout,
  getStagedDirection,
  applyStagedDirection,
  type AccountBalance,
  type ImportBatch,
  type LayoutBody,
  type LayoutPreview,
  type ProfileColumns,
  type RowEnvelope,
  type StagedDirection,
  type StagedRow,
} from './api';
import { listVendorRefs, vendorMatchesPayee, type VendorRef } from '../../shared/vendors';

import './imports.css';
import { appDate, appDateTime } from '../../shared/dates';

type RowState = 'pending' | 'duplicate' | 'posted' | 'discarded' | 'other';

function rowState(status: StagedRow['status']): RowState {
  if (status === 'duplicate') return 'duplicate';
  if (status === 'posted') return 'posted';
  if (status === 'discarded') return 'discarded';
  if (status === 'pending') return 'pending';
  return 'other';
}

/** BG-166: category picks live in sessionStorage, so navigating away and back loses nothing. */
const CATEGORIES_KEY = 'truebalance.sort.categories';

function loadSavedCategories(): Record<string, string> {
  try {
    const raw = sessionStorage.getItem(CATEGORIES_KEY);
    if (!raw) return {};
    const parsed = JSON.parse(raw) as unknown;
    if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) return {};
    const saved: Record<string, string> = {};
    for (const [key, value] of Object.entries(parsed as Record<string, unknown>)) {
      if (typeof value === 'string') saved[key] = value;
    }
    return saved;
  } catch {
    return {};
  }
}

/** The direction the server sends for a preview row, in words a person reads. */
const DIRECTIONS: Record<string, string> = { MoneyIn: 'money in', MoneyOut: 'money out' };

/** A preview row's direction as words. An unknown code adds no words rather than showing the code. */
function directionWords(direction: string): string {
  return DIRECTIONS[direction] ?? '';
}

function extLabel(extension: string): string {
  return extension.replace('.', '').toUpperCase() || 'FILE';
}

// CSV and PDF columns and signs are only guesses until a person confirms them.
/** How many tables the preview found. Older previews without the field count as one. */
function tablesOf(preview: LayoutPreview): number {
  return preview.tableCount ?? 1;
}

/** Every file type whose columns and signs a person confirms before import (TD-183: Word and HTML too). */
function needsLayout(extension: string): boolean {
  return ['.csv', 'csv', '.pdf', 'pdf', '.docx', 'docx', '.html', '.htm', 'html', 'htm'].includes(extension.toLowerCase());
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
  const [categories, setCategories] = useState<Record<string, string>>(loadSavedCategories);
  const [repeat, setRepeat] = useState<{ row: StagedRow; pairAccountId?: string } | null>(null);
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
  // TD-183: the table a two-table Word or HTML file is read from; undefined means the first table.
  const [tablePick, setTablePick] = useState<number | undefined>(undefined);
  const [previewOk, setPreviewOk] = useState(false);
  const [layoutError, setLayoutError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [bulkCategory, setBulkCategory] = useState('');
  const [posting, setPosting] = useState(false);
  const [postAllNote, setPostAllNote] = useState('');
  const bookYear = useBookTaxYear();

  /** BG-202: the year this row posts to, when it is not the book year; null when it is. */
  const postYear = (rowDate: string): number | null => yearOutsideBookYear(rowDate, bookYear);
  const [confirmAll, setConfirmAll] = useState(false);
  const [startBalance, setStartBalance] = useState<number | null>(null);
  const [broughtIn, setBroughtIn] = useState(false);
  const [confirmDiscard, setConfirmDiscard] = useState(false);
  const [discarded, setDiscarded] = useState(false);
  const [discardError, setDiscardError] = useState<string | null>(null);
  /** BG-225: the owner's direction pick when a single Amount column carries no signs; null until picked. */
  const [directionPick, setDirectionPick] = useState<'out' | 'in' | 'kept' | null>(null);
  /** BG-244: the server's answer on a staged paper batch's unsigned Amount column, and the pick's error. */
  const [stagedDirection, setStagedDirection] = useState<StagedDirection | null>(null);
  const [directionError, setDirectionError] = useState<string | null>(null);

  // BG-225: a single Amount column whose values carry no minus sign reads as one direction for
  // every row, so an expense can import as money in with no word of warning. The preview amount
  // keeps the file's own sign under both signed layouts, so "no negative amounts" is the tell.
  const unsignedWarning = !sides && preview !== null && preview.rows.length > 0
    && preview.rows.every((row) => row.amount >= 0)
    && preview.rows.every((row) => row.direction === preview.rows[0]?.direction);

  const vendorsRoute = routes.find((route) => route.path === '/vendors');
  const openBatch = batches?.find((batch) => batch.id === openId) ?? null;
  // A paper only becomes a batch once it is checked and Added, so the empty state names that step.
  const inbox = routes.find((route) => route.path === '/papers');

  /** The vendor whose name matches the row's payee text, whole words only. Money-in rows never get one. */
  const suggestedVendorId = (row: StagedRow): string | null => {
    if (Number(row.amount) > 0) return null;
    return vendors.find((vendor) => vendorMatchesPayee(vendor.name, row.description))?.id ?? null;
  };

  useEffect(() => {
    let active = true;
    Promise.all([listBatches(), listAccounts(), listVendorRefs().catch(() => [] as VendorRef[])])
      .then(([nextBatches, nextAccounts, nextVendors]) => {
        if (!active) return;
        setBatches(nextBatches);
        setAccounts(nextAccounts.filter((a) => a.isActive !== false));
        setVendors(nextVendors);
      })
      .catch((error: unknown) => {
        if (active) setLoadError(errorText(error));
      });
    return () => {
      active = false;
    };
  }, []);

  // BG-166: every pick is written through, so a nav-away or a reload keeps it.
  useEffect(() => {
    try {
      sessionStorage.setItem(CATEGORIES_KEY, JSON.stringify(categories));
    } catch {
      // A full or blocked sessionStorage must not break sorting; the picks stay in memory.
    }
  }, [categories]);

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
    setDirectionPick(null);
  };

  /** BG-225: the pick drives the same moneyOut control the import body is built from, so the
      choice needs no separate path to the backend. With no minus signs in the file, a plus
      sign is the only way a row can read as money out. */
  const pickDirection = (choice: 'out' | 'in' | 'kept') => {
    setDirectionPick(choice);
    if (choice === 'out') setMoneyOut('plus');
    if (choice === 'in') setMoneyOut('minus');
  };

  /** BG-244: on a staged paper batch the pick restates the staged rows on the server, then the rows reload. */
  const pickStagedDirection = async (choice: 'out' | 'in' | 'kept') => {
    if (!openId) return;
    setDirectionPick(choice);
    setDirectionError(null);
    try {
      await applyStagedDirection(openId, choice);
      await loadRows(openId);
      try {
        setStagedDirection(await getStagedDirection(openId));
      } catch {
        setStagedDirection(null);
      }
    } catch (error) {
      setDirectionError(errorText(error));
    }
  };

  // BG-166: a reload merges suggestions under the picks already made — a server
  // suggestion never overrides what the person picked, and a pick is never dropped.
  const loadRows = async (batchId: string) => {
    try {
      const next = await listRows(batchId);
      setRows(next);
      setRowsError(null);
      setCategories((current) => {
        const merged = { ...current };
        for (const item of next) {
          if (item.suggestedCategoryAccountId && !merged[item.row.id]) {
            merged[item.row.id] = item.suggestedCategoryAccountId;
          }
        }
        return merged;
      });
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
    setRepeat(null);
    setReviewed({});
    setVendorPick({});
    setBulkCategory('');
    setPostAllNote('');
    setStartBalance(null);
    setStagedDirection(null);
    setDirectionError(null);
    setTablePick(undefined);
    if (batchState(batch.status) === 'staged') {
      await loadRows(batch.id);
      // BG-244: a staged paper batch can carry an unsigned Amount column; ask the server
      // whether this one waits for the direction pick. A failed read shows no panel.
      try {
        setStagedDirection(await getStagedDirection(batch.id));
      } catch {
        setStagedDirection(null);
      }
    }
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
      amountLayout: signed ? (moneyOut === 'plus' ? 'signedReversed' : 'signed') : 'debitCredit',
      debitsCarryMinus: signed ? false : moneyOut === 'minus',
    };
  };

  /** Reads the file with the given table (or the last table picked, or the first). */
  const runPreview = async (pick?: number) => {
    if (!openId) return;
    const table = pick ?? tablePick;
    setBusy(true);
    setLayoutError(null);
    clearPreview();
    try {
      const result = await previewLayout(openId, table);
      // The preview rows come from the layout the server read, so the controls must match it,
      // or the import would use a different sign than the rows the user just approved.
      const read = result.layout;
      if (read.amountLayout === 'debitCredit') {
        setSides(true);
        setMoneyOut(read.debitsCarryMinus ? 'minus' : 'plus');
      } else if (read.amountLayout === 'signed' || read.amountLayout === 'signedReversed') {
        setSides(false);
        setMoneyOut(read.amountLayout === 'signedReversed' ? 'plus' : 'minus');
      }
      setPreview(result);
      if (result.balanceCheck === 'failed') {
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
    // BG-225: no import while an unsigned column still waits for the owner's direction pick.
    if (!openId || !previewOk || (unsignedWarning && directionPick === null)) return;
    setBusy(true);
    setLayoutError(null);
    const mapped = columns();
    // A two-table file sends the table the preview read, so the import reads that same table.
    const tableIndex = preview && (preview.tableCount ?? 1) > 1 ? (preview.tableIndex ?? 0) : undefined;
    const layout: LayoutBody = {
      amountLayout: mapped.amountLayout,
      debitsCarryMinus: mapped.debitsCarryMinus,
      ...(tableIndex === undefined ? {} : { tableIndex }),
    };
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

  // BG-167: a row matched as one side of a transfer posts against the other side's
  // account, so the entry moves the money between your own accounts once.
  // BG-229: after a post the rows reload so every status label and count follows
  // the server, not the local guess. postAll passes skipRefresh and reloads once.
  const post = async (row: StagedRow, categoryOverride?: string, skipRefresh = false, confirmedTwice = false): Promise<boolean> => {
    const lines = splits[row.id];
    const category = categoryOverride ?? (lines ? lines[0]?.categoryAccountId : categories[row.id]);
    if (!category) {
      // BG-226: a Post that cannot go through says why, never a silent no-op.
      setRowError((current) => ({ ...current, [row.id]: 'Pick a category first.' }));
      return false;
    }
    const duplicate = rowState(row.status) === 'duplicate';
    const needsReview = row.isExperimental || row.balanceCheckFailed;
    try {
      await postRow(row.id, {
        categoryAccountId: category,
        allowDuplicate: duplicate && confirmedTwice,
        reviewed: needsReview && Boolean(reviewed[row.id]),
        vendorId: Number(row.amount) > 0 ? null : vendorPick[row.id] ?? suggestedVendorId(row),
        ...(lines ? { splitLines: lines.map((line) => ({ categoryAccountId: line.categoryAccountId, amount: fromCents(parseCents(line.amount) ?? 0) })) } : {}),
        ...(twice[row.id] ? { allowSecondTransfer: true } : {}),
      });
      setPostedLocal((current) => ({ ...current, [row.id]: true }));
      closeSplit(row.id);
      setRowError((current) => ({ ...current, [row.id]: '' }));
      if (!skipRefresh && openId) await loadRows(openId);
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
      // BG-229: the batch list reloads so its status and caption follow the server.
      setBatches(await listBatches().catch(() => batches ?? []));
    } catch (error) {
      setDiscardError(errorText(error));
    }
  };

  const showLayout = openBatch !== null && needsLayout(openBatch.extension)
    && batchState(openBatch.status) !== 'staged' && !broughtIn;
  const staged = (openBatch !== null && batchState(openBatch.status) === 'staged') || broughtIn;
  // BG-244: a staged paper batch whose Amount column carries no signs waits for the direction
  // pick before anything posts; the pick itself is what enables the post buttons.
  const directionPending = staged && Boolean(stagedDirection?.applies) && directionPick === null;
  const anyPosted = (rows ?? []).some((item) => postedLocal[item.row.id] || rowState(item.row.status) === 'posted');

  const waiting = (rows ?? []).filter((item) => {
    const state = rowState(item.row.status);
    return !postedLocal[item.row.id] && (state === 'pending' || state === 'duplicate');
  });
  // BG-244: the warning and the three radios show on a staged paper batch with an unsigned
  // Amount column while rows still wait; the pick restates them on the server.
  const showStagedDirection = openBatch !== null && staged && Boolean(stagedDirection?.applies)
    && waiting.length > 0 && !discarded;
  // Post all takes only the plain lines. Anything that asks a question waits for a person.
  // BG-165: the server answers canPost from the split gate, which is false for every plain
  // row (there are no split lines to add up), so that answer only blocks a row that
  // actually carries server split lines.
  const ready = waiting.filter(
    (item) =>
      rowState(item.row.status) === 'pending' &&
      Boolean(categories[item.row.id]) &&
      !splits[item.row.id] &&
      !item.pairRowId &&
      !item.bookedEntryId &&
      !directionPending &&
      ((item.splitLines?.length ?? 0) === 0 || item.canPost !== false) &&
      (!(item.row.isExperimental || item.row.balanceCheckFailed) || Boolean(reviewed[item.row.id])),
  );

  const readyOut = ready.reduce((sum, item) => sum + (Number(item.row.amount) < 0 ? -Number(item.row.amount) : 0), 0);
  const readyIn = ready.reduce((sum, item) => sum + (Number(item.row.amount) > 0 ? Number(item.row.amount) : 0), 0);

  const accountNamed = (id?: string | null) => accounts.find((account) => account.accountId === id)?.name ?? 'an account';

  const postAll = async () => {
    setConfirmAll(false);
    setPosting(true);
    setPostAllNote('');
    let done = 0;
    for (const item of ready) {
      if (await post(item.row, undefined, true)) done += 1;
    }
    // BG-229: one reload after the loop, so every status and count matches the server.
    if (openId) await loadRows(openId);
    setBatches(await listBatches().catch(() => batches ?? []));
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
        <p>
          No batches are waiting. A paper lands here once you check it and press Add in the{' '}
          {inbox ? <a href={`#${inbox.path}`}>{inbox.label}</a> : 'Paper inbox'}.
        </p>
      )}

      {batches && batches.length > 0 && (
        <ul className="imports-batches">
          {batches.map((batch) => (
            <li key={batch.id}>
              <span>
                {batch.sourceName ? `${batch.sourceName} · ` : ''}
                {batchCaption(batch.extension, batch.status, batch.resetCount, batch.waiting)}
                {batch.createdAtUtc ? `, added ${appDateTime(batch.createdAtUtc)}` : ''}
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
          <ExamplePanel spec={BANK_EXAMPLE} />
          <div className="imports-field">
            <label htmlFor="bank-name">Bank name</label>
            <input id="bank-name" type="text" value={bankName} onChange={(event) => { setBankName(event.target.value); clearPreview(); }} />
          </div>
          <div className="imports-field">
            <label htmlFor="bank-account">Bank account</label>
            <select id="bank-account" value={bankAccountId} onChange={(event) => { setBankAccountId(event.target.value); clearPreview(); }}>
              <option value="">Choose the bank account</option>
              {filterBankOrCardAccounts(accounts).map((account) => (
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
                  {appDate(String(row.date))} {row.description}
                  {directionWords(row.direction) ? ` ${directionWords(row.direction)}` : ''} {money(row.amount)}
                </li>
              ))}
              {preview.rows.length === 0 && <li>The preview came back with no rows to show.</li>}
            </ul>
          )}
          {preview && (tablesOf(preview) > 1) && (
            <div className="imports-field">
              <p>{`This file has ${tablesOf(preview)} tables.`}</p>
              <label htmlFor="table-pick">Table to read</label>
              <select
                id="table-pick"
                value={String(preview.tableIndex ?? 0)}
                onChange={(event) => {
                  const next = Number(event.target.value);
                  setTablePick(next);
                  void runPreview(next);
                }}
              >
                {Array.from({ length: tablesOf(preview) }, (_, index) => (
                  <option key={index} value={index}>{`Table ${index + 1}`}</option>
                ))}
              </select>
            </div>
          )}
          {preview && ((preview.columns ?? []).length > 0 || (preview.notImported ?? []).length > 0) && (
            <ul className="imports-preview" aria-label="Columns the import reads">
              {(preview.columns ?? []).map((column) => (
                <li key={`read-${column.header}`}>{`${column.header} is read as the ${column.role}.`}</li>
              ))}
              {(preview.notImported ?? []).map((header) => (
                <li key={`skip-${header}`}>{`${header} will not be imported.`}</li>
              ))}
            </ul>
          )}
          {unsignedWarning && preview && (
            <div className="imports-box" role="group" aria-label="Amount direction">
              <p>
                No amount in this file has a minus sign, so every row reads as {directionWords(preview.rows[0]?.direction ?? '')}.
                If the Amount column carries no signs at all, pick which way the money moves before importing.
              </p>
              <label>
                <input type="radio" name="amount-direction" checked={directionPick === 'out'} onChange={() => pickDirection('out')} />
                All money out
              </label>
              <label>
                <input type="radio" name="amount-direction" checked={directionPick === 'in'} onChange={() => pickDirection('in')} />
                All money in
              </label>
              <label>
                <input type="radio" name="amount-direction" checked={directionPick === 'kept'} onChange={() => pickDirection('kept')} />
                The signs are correct
              </label>
            </div>
          )}
          {layoutError && <Problem message={layoutError} routes={routes} />}
          <div className="imports-bar">
            <button type="button" className="imports-quiet" disabled={busy || bankName.trim() === '' || bankAccountId === ''} onClick={() => void runPreview()}>
              Preview the layout
            </button>
            <button type="submit" disabled={!previewOk || busy || bankName.trim() === '' || bankAccountId === '' || (unsignedWarning && directionPick === null)}>
              Looks right, import it
            </button>
          </div>
        </form>
      )}

      {rowsError && <Problem message={rowsError} routes={routes} />}

      {showStagedDirection && stagedDirection && (
        <div className="imports-box" role="group" aria-label="Amount direction">
          <p>
            No amount in this file has a minus sign, so every row reads as {directionWords(stagedDirection.direction ?? '')}.
            If the Amount column carries no signs at all, pick which way the money moves before posting.
          </p>
          <label>
            <input type="radio" name="staged-amount-direction" checked={directionPick === 'out'} onChange={() => void pickStagedDirection('out')} />
            All money out
          </label>
          <label>
            <input type="radio" name="staged-amount-direction" checked={directionPick === 'in'} onChange={() => void pickStagedDirection('in')} />
            All money in
          </label>
          <label>
            <input type="radio" name="staged-amount-direction" checked={directionPick === 'kept'} onChange={() => void pickStagedDirection('kept')} />
            The signs are correct
          </label>
        </div>
      )}
      {directionError && <Problem message={directionError} routes={routes} />}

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
        <div className="imports-scroll">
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
              const splitTotalCents = toCents(Math.abs(Number(row.amount)));
              const leftCents = lines ? leftToSplitCents(splitTotalCents, lines) : 0;
              const splitReady = lines ? splitsAddUp(splitTotalCents, lines) : false;
              const other = item.pairRowId ? (rows ?? []).find((candidate) => candidate.row.id === item.pairRowId)?.row : undefined;
              const blocked = lines
                ? !splitReady || (needsReview && !reviewed[row.id]) || directionPending
                : !category || (needsReview && !reviewed[row.id]) || directionPending;
              const categoryName = accounts.find((account) => account.accountId === category)?.name;
              return (
                <tr key={row.id}>
                  <td>
                    {appDate(String(row.date))}
                    {/* BG-202: a row dated in another year posts into that year, so it says so
                        before Post, the same way the journal entry form does (BG-183). */}
                    {postYear(row.date) !== null && (
                      <div className="imports-year">This posts to {postYear(row.date)}</div>
                    )}
                  </td>
                  <td className="imports-desc imports-text">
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
                      <>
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
                      {category !== '' && category === rows?.find((item) => item.row.id === row.id)?.suggestedCategoryAccountId && (
                        <p className="imports-note">Suggested: the category you used last time for this payee.</p>
                      )}
                      </>
                    )}
                  </td>
                  <td className={posted ? 'imports-text' : undefined}>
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
                        <div className="imports-dup">
                          {item.bookedFromExpense
                            ? 'Already in your books as a posted expense'
                            : 'Already in your books from the other account'}
                        </div>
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
                        {/* BG-167: a matched transfer row still posts — against the other side's account. */}
                        <button
                          type="button"
                          aria-label={duplicate ? `Post anyway for row ${row.rowNumber}` : `Post row ${row.rowNumber}`}
                          disabled={
                            (!item.pairAccountId && !category) ||
                            (needsReview && !reviewed[row.id]) ||
                            directionPending
                          }
                          onClick={() => (duplicate ? setRepeat({ row, pairAccountId: item.pairAccountId ?? undefined }) : void post(row, item.pairAccountId ?? undefined))}
                        >
                          {duplicate ? 'Post anyway' : 'Post'}
                        </button>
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
                        <button type="button" aria-label={duplicate ? `Post anyway for row ${row.rowNumber}` : `Post row ${row.rowNumber}`} disabled={blocked} onClick={() => (duplicate ? setRepeat({ row }) : void post(row))}>
                          {duplicate ? 'Post anyway' : 'Post'}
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
              <td colSpan={4}>{rows.length} {rows.length === 1 ? 'row' : 'rows'}</td>
              <td className="num">{money(total)}</td>
              <td />
              <td />
            </tr>
          </tfoot>
        </table>
        </div>
      )}

      {repeat && (
        // A modal dialog sits in the top layer, so the warning cannot scroll away with the table.
        <dialog
          className="imports-repeat"
          aria-labelledby="repeat-title"
          ref={(el) => {
            if (!el || el.open) return;
            if (el.showModal) el.showModal();
            else el.setAttribute('open', '');
          }}
          onClose={() => setRepeat(null)}
        >
          <h2 id="repeat-title">Post this a second time?</h2>
          <p>
            {`This looks like a line from an earlier import. Posting it puts ${money(Math.abs(Number(repeat.row.amount)))} in your books again, between ${accountNamed(repeat.row.bankAccountId)} and ${
              repeat.pairAccountId ? accountNamed(repeat.pairAccountId)
                : (splits[repeat.row.id]?.map((line) => line.categoryAccountId) ?? [categories[repeat.row.id]]).map(accountNamed).join(', ')}.`}
          </p>
          <p><strong>{`The ${Number(repeat.row.amount) > 0 ? 'payment' : 'purchase'} will be counted twice.`}</strong></p>
          <div className="imports-bar">
            <button type="button" className="imports-quiet" autoFocus onClick={() => setRepeat(null)}>Go back</button>
            <button type="button" onClick={() => { setRepeat(null); void post(repeat.row, repeat.pairAccountId, false, true); }}>Post it twice</button>
          </div>
        </dialog>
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
