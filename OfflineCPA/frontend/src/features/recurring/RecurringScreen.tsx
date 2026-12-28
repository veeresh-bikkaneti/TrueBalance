import { Fragment, useCallback, useEffect, useState } from 'react';

import { ApiError } from '../../shared/api';
import { appDate } from '../../shared/dates';
import { EntryChoice, type Entry } from '../../shared/EntryChoice';
import { money, parseCents } from '../../shared/splits';
import type { VendorRef } from '../../shared/vendors';

import {
  categoryAccountsOf,
  createCategoryRule,
  createRecurringEntry,
  deleteCategoryRule,
  deleteRecurringOccurrence,
  getBooksKind,
  getRecurringOverview,
  listAccounts,
  listCategoryRules,
  listVendors,
  moneyAccountsOf,
  moveCategoryRule,
  postRecurringOccurrence,
  skipRecurringOccurrence,
  stopRecurringEntry,
  updateCategoryRule,
  updateRecurringEntry,
  updateRecurringOccurrence,
  type Account,
  type CategoryRuleDto,
  type RecentOccurrenceDto,
  type RecurringDueDto,
  type RecurringEntryDto,
  type RecurringFrequency,
  type RecurringOverviewDto,
  type SkippedOccurrenceDto,
} from './api';

import './recurring.css';

type Tab = 'entries' | 'rules';
type FieldError = { field: string; message: string };

interface ReviewDraft {
  date: string;
  amount: string;
  moneyAccountId: string;
  categoryAccountId: string;
  purpose: string;
  vendorId: string;
  entry: Entry | null;
}

interface EntryDraft {
  direction: '' | 'out' | 'in';
  payee: string;
  amount: string;
  categoryAccountId: string;
  moneyAccountId: string;
  frequency: '' | RecurringFrequency;
  date: string;
}

interface OccurrenceDraft {
  date: string;
  amount: string;
  moneyAccountId: string;
  categoryAccountId: string;
  purpose: string;
  vendorId: string;
}

interface RuleDraft {
  payeeContains: string;
  direction: '' | 'out' | 'in';
  categoryAccountId: string;
  moneyAccountId: string;
}

const EMPTY_ENTRY_DRAFT: EntryDraft = {
  direction: '',
  payee: '',
  amount: '',
  categoryAccountId: '',
  moneyAccountId: '',
  frequency: '',
  date: '',
};

const EMPTY_RULE_DRAFT: RuleDraft = {
  payeeContains: '',
  direction: '',
  categoryAccountId: '',
  moneyAccountId: '',
};

const errorText = (error: unknown) =>
  error instanceof ApiError ? error.message : 'Something went wrong. Try again.';

const parseAmount = (raw: string): number | null => {
  const cents = parseCents(raw.replace(/[,\s]/g, ''));
  return cents !== null && cents > 0 ? cents / 100 : null;
};

const accountLabel = (accounts: readonly Account[], id: string) =>
  accounts.find((a) => a.accountId === id)?.name ?? 'Not in your accounts';

const formatRepeats = (frequency: RecurringFrequency, anchorDate: string) => {
  if (frequency === 'weekly') return 'Weekly';
  if (frequency === 'yearly') return 'Yearly';
  const day = Number(anchorDate.slice(8, 10));
  return Number.isFinite(day) && day > 0 ? `Monthly, day ${day}` : 'Monthly';
};

const isDateError = (message: string) => /\blocked\b|\bdate\b|\byear\b/i.test(message);

const invalidProps = (error: FieldError | null, field: string, errorId: string) =>
  error?.field === field ? { 'aria-invalid': true as const, 'aria-describedby': errorId } : {};

const fieldErrorNode = (error: FieldError | null, field: string, errorId: string) =>
  error?.field === field ? (
    <span id={errorId} role="alert" className="err">
      {error.message}
    </span>
  ) : null;

function EntryForm({
  mode,
  draft,
  error,
  errorId,
  accounts,
  busy,
  onChange,
  onSubmit,
  onCancel,
  onDelete,
}: {
  mode: 'add' | 'edit';
  draft: EntryDraft;
  error: FieldError | null;
  errorId: string;
  accounts: readonly Account[];
  busy: boolean;
  onChange: (patch: Partial<EntryDraft>) => void;
  onSubmit: () => void;
  onCancel: () => void;
  onDelete?: () => void;
}) {
  const moneyIn = draft.direction === '' ? null : draft.direction === 'in';
  const categories = categoryAccountsOf(accounts, moneyIn, mode === 'edit' ? draft.categoryAccountId : undefined);
  const moneyList = moneyAccountsOf(accounts, mode === 'edit' ? draft.moneyAccountId : undefined);

  return (
    <form
      className="recurring-form"
      noValidate
      onSubmit={(e) => {
        e.preventDefault();
        onSubmit();
      }}
    >
      <div className="recurring-fields">
        <div className="recurring-field">
          <label>
            Money in or out
            <select
              value={draft.direction}
              onChange={(e) => onChange({ direction: e.target.value as EntryDraft['direction'], categoryAccountId: '' })}
              {...invalidProps(error, 'direction', errorId)}
            >
              {mode === 'add' && <option value="">Choose one</option>}
              <option value="out">Money out</option>
              <option value="in">Money in</option>
            </select>
          </label>
          {fieldErrorNode(error, 'direction', errorId)}
        </div>

        <div className="recurring-field">
          <label>
            Payee
            <input
              type="text"
              value={draft.payee}
              onChange={(e) => onChange({ payee: e.target.value })}
              {...invalidProps(error, 'payee', errorId)}
            />
          </label>
          {fieldErrorNode(error, 'payee', errorId)}
        </div>

        <div className="recurring-field">
          <label>
            Amount ($)
            <input
              type="text"
              inputMode="decimal"
              value={draft.amount}
              onChange={(e) => onChange({ amount: e.target.value })}
              {...invalidProps(error, 'amount', errorId)}
            />
          </label>
          {fieldErrorNode(error, 'amount', errorId)}
        </div>

        <div className="recurring-field">
          <label>
            Category
            <select
              value={draft.categoryAccountId}
              onChange={(e) => onChange({ categoryAccountId: e.target.value })}
              {...invalidProps(error, 'categoryAccountId', errorId)}
            >
              <option value="">Choose one</option>
              {categories.map((a) => (
                <option key={a.accountId} value={a.accountId}>
                  {a.code} {a.name}
                </option>
              ))}
            </select>
          </label>
          {fieldErrorNode(error, 'categoryAccountId', errorId)}
        </div>

        <div className="recurring-field">
          <label>
            {mode === 'add' ? 'Paid from (or into)' : 'Paid from'}
            <select
              value={draft.moneyAccountId}
              onChange={(e) => onChange({ moneyAccountId: e.target.value })}
              {...invalidProps(error, 'moneyAccountId', errorId)}
            >
              <option value="">Choose one</option>
              {moneyList.map((a) => (
                <option key={a.accountId} value={a.accountId}>
                  {a.code} {a.name}
                </option>
              ))}
            </select>
          </label>
          {fieldErrorNode(error, 'moneyAccountId', errorId)}
        </div>

        <div className="recurring-field">
          <label>
            {mode === 'add' ? 'Repeats' : 'Frequency'}
            <select
              value={draft.frequency}
              onChange={(e) => onChange({ frequency: e.target.value as EntryDraft['frequency'] })}
              {...invalidProps(error, 'frequency', errorId)}
            >
              {mode === 'add' && <option value="">Choose one</option>}
              <option value="weekly">Weekly</option>
              <option value="monthly">Monthly</option>
              <option value="yearly">Yearly</option>
            </select>
          </label>
          {fieldErrorNode(error, 'frequency', errorId)}
        </div>

        <div className="recurring-field">
          <label>
            {mode === 'add' ? 'First date' : 'Next date'}
            <input
              type="date"
              value={draft.date}
              onChange={(e) => onChange({ date: e.target.value })}
              {...invalidProps(error, 'date', errorId)}
            />
          </label>
          {fieldErrorNode(error, 'date', errorId)}
        </div>
      </div>

      {mode === 'add' && (
        <p className="recurring-footnote">Day 29, 30 or 31 uses the last day in shorter months.</p>
      )}
      {error && error.field === '' && (
        <p role="alert" className="err">
          {error.message}
        </p>
      )}

      <div className="recurring-row">
        <button type="submit" className="btn btn-primary" disabled={busy}>
          {mode === 'add' ? 'Save repeating entry' : 'Save changes'}
        </button>
        <button type="button" className="btn btn-quiet" disabled={busy} onClick={onCancel}>
          Cancel
        </button>
        {onDelete && (
          <button type="button" className="btn btn-quiet" disabled={busy} onClick={onDelete}>
            Delete
          </button>
        )}
      </div>
    </form>
  );
}

function RuleForm({
  mode,
  draft,
  error,
  errorId,
  accounts,
  busy,
  onChange,
  onSubmit,
  onCancel,
  onDelete,
}: {
  mode: 'add' | 'edit';
  draft: RuleDraft;
  error: FieldError | null;
  errorId: string;
  accounts: readonly Account[];
  busy: boolean;
  onChange: (patch: Partial<RuleDraft>) => void;
  onSubmit: () => void;
  onCancel: () => void;
  onDelete?: () => void;
}) {
  const moneyIn = draft.direction === '' ? null : draft.direction === 'in';
  const categories = categoryAccountsOf(accounts, moneyIn, mode === 'edit' ? draft.categoryAccountId : undefined);
  const moneyList = moneyAccountsOf(accounts, mode === 'edit' ? draft.moneyAccountId : undefined);

  return (
    <form
      className="recurring-form"
      noValidate
      onSubmit={(e) => {
        e.preventDefault();
        onSubmit();
      }}
    >
      <div className="recurring-fields">
        <div className="recurring-field">
          <label>
            Payee contains
            <input
              type="text"
              value={draft.payeeContains}
              onChange={(e) => onChange({ payeeContains: e.target.value })}
              {...invalidProps(error, 'payeeContains', errorId)}
            />
          </label>
          {fieldErrorNode(error, 'payeeContains', errorId)}
        </div>

        <div className="recurring-field">
          <label>
            Money in or out
            <select
              value={draft.direction}
              onChange={(e) => onChange({ direction: e.target.value as RuleDraft['direction'], categoryAccountId: '' })}
              {...invalidProps(error, 'direction', errorId)}
            >
              {mode === 'add' && <option value="">Choose one</option>}
              <option value="out">Money out</option>
              <option value="in">Money in</option>
            </select>
          </label>
          {fieldErrorNode(error, 'direction', errorId)}
        </div>

        <div className="recurring-field">
          <label>
            Category
            <select
              value={draft.categoryAccountId}
              onChange={(e) => onChange({ categoryAccountId: e.target.value })}
              {...invalidProps(error, 'categoryAccountId', errorId)}
            >
              <option value="">Choose one</option>
              {categories.map((a) => (
                <option key={a.accountId} value={a.accountId}>
                  {a.code} {a.name}
                </option>
              ))}
            </select>
          </label>
          {fieldErrorNode(error, 'categoryAccountId', errorId)}
        </div>

        <div className="recurring-field">
          <label>
            Paid from (or into)
            <select
              value={draft.moneyAccountId}
              onChange={(e) => onChange({ moneyAccountId: e.target.value })}
              {...invalidProps(error, 'moneyAccountId', errorId)}
            >
              <option value="">Choose one</option>
              {moneyList.map((a) => (
                <option key={a.accountId} value={a.accountId}>
                  {a.code} {a.name}
                </option>
              ))}
            </select>
          </label>
          {fieldErrorNode(error, 'moneyAccountId', errorId)}
        </div>
      </div>

      {error && error.field === '' && (
        <p role="alert" className="err">
          {error.message}
        </p>
      )}

      <div className="recurring-row">
        <button type="submit" className="btn btn-primary" disabled={busy}>
          {mode === 'add' ? 'Save rule' : 'Save changes'}
        </button>
        <button type="button" className="btn btn-quiet" disabled={busy} onClick={onCancel}>
          Cancel
        </button>
        {onDelete && (
          <button type="button" className="btn btn-quiet" disabled={busy} onClick={onDelete}>
            Delete
          </button>
        )}
      </div>
    </form>
  );
}

/** Rules and repeating entries screen (TD-094). */
export function RecurringScreen() {
  const [tab, setTab] = useState<Tab>('entries');
  const [overview, setOverview] = useState<RecurringOverviewDto | null>(null);
  const [rules, setRules] = useState<CategoryRuleDto[]>([]);
  const [accounts, setAccounts] = useState<Account[]>([]);
  const [vendors, setVendors] = useState<VendorRef[]>([]);
  const [kind, setKind] = useState<string | null>(null);
  const [loaded, setLoaded] = useState(false);
  const [loadError, setLoadError] = useState('');
  const [saved, setSaved] = useState('');
  const [busy, setBusy] = useState(false);

  const [reviewKey, setReviewKey] = useState<string | null>(null);
  const [reviewDraft, setReviewDraft] = useState<ReviewDraft | null>(null);
  const [reviewError, setReviewError] = useState<FieldError | null>(null);

  const [editingEntryId, setEditingEntryId] = useState<string | null>(null);
  const [entryEditDraft, setEntryEditDraft] = useState<EntryDraft>(EMPTY_ENTRY_DRAFT);
  const [entryEditError, setEntryEditError] = useState<FieldError | null>(null);
  const [stoppingEntryId, setStoppingEntryId] = useState<string | null>(null);

  const [addEntryOpen, setAddEntryOpen] = useState(false);
  const [addEntryDraft, setAddEntryDraft] = useState<EntryDraft>(EMPTY_ENTRY_DRAFT);
  const [addEntryError, setAddEntryError] = useState<FieldError | null>(null);

  const [editingOccurrenceId, setEditingOccurrenceId] = useState<string | null>(null);
  const [occurrenceDraft, setOccurrenceDraft] = useState<OccurrenceDraft | null>(null);
  const [occurrenceError, setOccurrenceError] = useState<FieldError | null>(null);
  const [removingOccurrenceId, setRemovingOccurrenceId] = useState<string | null>(null);

  const [editingRuleId, setEditingRuleId] = useState<string | null>(null);
  const [ruleEditDraft, setRuleEditDraft] = useState<RuleDraft>(EMPTY_RULE_DRAFT);
  const [ruleEditError, setRuleEditError] = useState<FieldError | null>(null);
  const [deletingRuleId, setDeletingRuleId] = useState<string | null>(null);

  const [addRuleOpen, setAddRuleOpen] = useState(false);
  const [addRuleDraft, setAddRuleDraft] = useState<RuleDraft>(EMPTY_RULE_DRAFT);
  const [addRuleError, setAddRuleError] = useState<FieldError | null>(null);

  const household = kind === 'household';

  const load = useCallback(async () => {
    try {
      const [nextOverview, nextRules, nextAccounts, nextVendors, nextKind] = await Promise.all([
        getRecurringOverview(),
        listCategoryRules(),
        listAccounts().catch(() => [] as Account[]),
        listVendors().catch(() => [] as VendorRef[]),
        getBooksKind().catch(() => null),
      ]);
      setOverview(nextOverview);
      setRules(nextRules);
      setAccounts(nextAccounts);
      setVendors(nextVendors);
      setKind(nextKind);
      setLoadError('');
      setLoaded(true);
    } catch (err) {
      setLoadError(errorText(err));
      setLoaded(true);
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  const openReview = (due: RecurringDueDto) => {
    setSaved('');
    setReviewError(null);
    setReviewKey(`${due.id}:${due.periodKey}`);
    setReviewDraft({
      date: due.dueDate,
      amount: due.amount.toFixed(2),
      moneyAccountId: due.moneyAccountId,
      categoryAccountId: due.categoryAccountId,
      purpose: '',
      vendorId: '',
      entry: due.candidates.length > 0 ? null : { mode: 'new' },
    });
  };

  const closeReview = () => {
    setReviewKey(null);
    setReviewDraft(null);
    setReviewError(null);
  };

  const onPostDue = async (due: RecurringDueDto) => {
    if (!reviewDraft || busy) return;
    setSaved('');
    if (!reviewDraft.date) return setReviewError({ field: 'date', message: 'Choose a date.' });
    const parsedAmount = parseAmount(reviewDraft.amount);
    if (parsedAmount === null) return setReviewError({ field: 'amount', message: 'Enter an amount, like 1500.00.' });
    if (!reviewDraft.moneyAccountId) return setReviewError({ field: 'moneyAccountId', message: 'Choose the account.' });
    if (!reviewDraft.categoryAccountId) return setReviewError({ field: 'categoryAccountId', message: 'Choose a category.' });

    const needsPurpose = !household && !due.moneyIn;
    if (needsPurpose && !reviewDraft.purpose.trim()) {
      return setReviewError({ field: 'purpose', message: 'A business expense needs a business purpose first.' });
    }
    const entryToPost: Entry | null = due.candidates.length > 0 ? reviewDraft.entry : { mode: 'new' };
    if (!entryToPost) return setReviewError({ field: 'entry', message: 'Choose how to record this one.' });
    if (entryToPost.mode === 'existing' && !entryToPost.entryId) {
      return setReviewError({ field: 'entry', message: 'Choose the entry already in your books.' });
    }

    setBusy(true);
    setReviewError(null);
    try {
      await postRecurringOccurrence(due.id, {
        periodKey: due.periodKey,
        date: reviewDraft.date,
        amount: parsedAmount,
        moneyAccountId: reviewDraft.moneyAccountId,
        categoryAccountId: reviewDraft.categoryAccountId,
        purpose: needsPurpose ? reviewDraft.purpose.trim() : null,
        vendorId:
          needsPurpose && reviewDraft.vendorId && reviewDraft.vendorId !== 'none'
            ? reviewDraft.vendorId
            : null,
        entry: entryToPost,
      });
      closeReview();
      setSaved(
        entryToPost.mode === 'existing'
          ? 'Linked to the entry already in your books.'
          : 'Posted as a balanced entry.',
      );
      await load();
    } catch (err) {
      const message = errorText(err);
      setReviewError({ field: isDateError(message) ? 'date' : '', message });
    } finally {
      setBusy(false);
    }
  };

  const onSkip = async (due: RecurringDueDto) => {
    if (busy) return;
    setBusy(true);
    setSaved('');
    setLoadError('');
    try {
      await skipRecurringOccurrence(due.id, due.periodKey, due.dueDate);
      if (reviewKey === `${due.id}:${due.periodKey}`) closeReview();
      setSaved(`Skipped ${appDate(due.dueDate)} ${due.payee}.`);
      await load();
    } catch (err) {
      setLoadError(errorText(err));
    } finally {
      setBusy(false);
    }
  };

  const onUndoSkip = async (skipped: SkippedOccurrenceDto) => {
    if (busy) return;
    setBusy(true);
    setSaved('');
    setLoadError('');
    try {
      await deleteRecurringOccurrence(skipped.occurrenceId);
      setSaved(`Restored ${appDate(skipped.dueDate)} ${skipped.payee}.`);
      await load();
    } catch (err) {
      setLoadError(errorText(err));
    } finally {
      setBusy(false);
    }
  };

  const validateEntryDraft = (draft: EntryDraft): { error: FieldError | null; amount: number } => {
    if (!draft.direction) return { error: { field: 'direction', message: 'Choose money in or out.' }, amount: 0 };
    if (!draft.payee.trim()) return { error: { field: 'payee', message: 'Enter who this payment is to or from.' }, amount: 0 };
    const parsedAmount = parseAmount(draft.amount);
    if (parsedAmount === null) return { error: { field: 'amount', message: 'Enter an amount, like 1500.00.' }, amount: 0 };
    if (!draft.categoryAccountId) return { error: { field: 'categoryAccountId', message: 'Choose a category.' }, amount: 0 };
    if (!draft.moneyAccountId) return { error: { field: 'moneyAccountId', message: 'Choose the account.' }, amount: 0 };
    if (!draft.frequency) return { error: { field: 'frequency', message: 'Pick weekly, monthly, or yearly.' }, amount: 0 };
    if (!draft.date) return { error: { field: 'date', message: 'Pick a date.' }, amount: 0 };
    return { error: null, amount: parsedAmount };
  };

  const onCreateEntry = async () => {
    if (busy) return;
    setSaved('');
    const { error, amount } = validateEntryDraft(addEntryDraft);
    if (error) return setAddEntryError(error);
    setBusy(true);
    setAddEntryError(null);
    try {
      await createRecurringEntry({
        payee: addEntryDraft.payee.trim(),
        moneyIn: addEntryDraft.direction === 'in',
        amount,
        categoryAccountId: addEntryDraft.categoryAccountId,
        moneyAccountId: addEntryDraft.moneyAccountId,
        frequency: addEntryDraft.frequency as RecurringFrequency,
        firstDate: addEntryDraft.date,
      });
      setAddEntryDraft(EMPTY_ENTRY_DRAFT);
      setAddEntryOpen(false);
      setSaved('Repeating entry saved.');
      await load();
    } catch (err) {
      const message = errorText(err);
      setAddEntryError({ field: isDateError(message) ? 'date' : '', message });
    } finally {
      setBusy(false);
    }
  };

  const startEditEntry = (entry: RecurringEntryDto) => {
    setSaved('');
    setStoppingEntryId(null);
    setEntryEditError(null);
    setEditingEntryId(entry.id);
    setEntryEditDraft({
      direction: entry.moneyIn ? 'in' : 'out',
      payee: entry.payee,
      amount: entry.amount.toFixed(2),
      categoryAccountId: entry.categoryAccountId,
      moneyAccountId: entry.moneyAccountId,
      frequency: entry.frequency,
      date: entry.nextDate,
    });
  };

  const onSaveEntryEdit = async (entryId: string) => {
    if (busy) return;
    setSaved('');
    const { error, amount } = validateEntryDraft(entryEditDraft);
    if (error) return setEntryEditError(error);
    setBusy(true);
    setEntryEditError(null);
    try {
      await updateRecurringEntry(entryId, {
        payee: entryEditDraft.payee.trim(),
        moneyIn: entryEditDraft.direction === 'in',
        amount,
        categoryAccountId: entryEditDraft.categoryAccountId,
        moneyAccountId: entryEditDraft.moneyAccountId,
        frequency: entryEditDraft.frequency as RecurringFrequency,
        nextDate: entryEditDraft.date,
      });
      setEditingEntryId(null);
      setSaved('Repeating entry saved.');
      await load();
    } catch (err) {
      const message = errorText(err);
      setEntryEditError({ field: isDateError(message) ? 'date' : '', message });
    } finally {
      setBusy(false);
    }
  };

  const onStopEntry = async (entry: RecurringEntryDto) => {
    if (busy) return;
    setBusy(true);
    setSaved('');
    setLoadError('');
    try {
      await stopRecurringEntry(entry.id);
      setStoppingEntryId(null);
      setEditingEntryId(null);
      setSaved(`Stopped repeating ${entry.payee}.`);
      await load();
    } catch (err) {
      setLoadError(errorText(err));
    } finally {
      setBusy(false);
    }
  };

  const startEditOccurrence = (occ: RecentOccurrenceDto) => {
    setSaved('');
    setRemovingOccurrenceId(null);
    setOccurrenceError(null);
    setEditingOccurrenceId(occ.occurrenceId);
    setOccurrenceDraft({
      date: occ.postedDate ?? occ.dueDate,
      amount: occ.amount.toFixed(2),
      moneyAccountId: occ.moneyAccountId,
      categoryAccountId: occ.categoryAccountId,
      purpose: occ.purpose ?? '',
      vendorId: occ.vendorId ?? '',
    });
  };

  const onSaveOccurrenceEdit = async (occ: RecentOccurrenceDto) => {
    if (!occurrenceDraft || busy) return;
    setSaved('');
    if (!occurrenceDraft.date) return setOccurrenceError({ field: 'date', message: 'Choose a date.' });
    const parsedAmount = parseAmount(occurrenceDraft.amount);
    if (parsedAmount === null) return setOccurrenceError({ field: 'amount', message: 'Enter an amount, like 1500.00.' });
    if (!occurrenceDraft.moneyAccountId) return setOccurrenceError({ field: 'moneyAccountId', message: 'Choose the account.' });
    if (!occurrenceDraft.categoryAccountId) return setOccurrenceError({ field: 'categoryAccountId', message: 'Choose a category.' });

    const needsPurpose = !household && !occ.moneyIn;
    if (needsPurpose && !occurrenceDraft.purpose.trim()) {
      return setOccurrenceError({ field: 'purpose', message: 'A business expense needs a business purpose first.' });
    }
    setBusy(true);
    setOccurrenceError(null);
    try {
      await updateRecurringOccurrence(occ.occurrenceId, {
        date: occurrenceDraft.date,
        amount: parsedAmount,
        moneyAccountId: occurrenceDraft.moneyAccountId,
        categoryAccountId: occurrenceDraft.categoryAccountId,
        purpose: needsPurpose ? occurrenceDraft.purpose.trim() : null,
        vendorId:
          needsPurpose && occurrenceDraft.vendorId && occurrenceDraft.vendorId !== 'none'
            ? occurrenceDraft.vendorId
            : null,
      });
      setEditingOccurrenceId(null);
      setOccurrenceDraft(null);
      setSaved(
        occ.state === 'linked'
          ? 'Updated the link; the entry in your books stayed as it was.'
          : 'Saved. The old entry was reversed and one new entry was posted.',
      );
      await load();
    } catch (err) {
      const message = errorText(err);
      setOccurrenceError({ field: isDateError(message) ? 'date' : '', message });
    } finally {
      setBusy(false);
    }
  };

  const onRemoveOccurrence = async (occ: RecentOccurrenceDto) => {
    if (busy) return;
    setBusy(true);
    setSaved('');
    setLoadError('');
    try {
      await deleteRecurringOccurrence(occ.occurrenceId);
      setRemovingOccurrenceId(null);
      setSaved(
        occ.state === 'linked'
          ? 'Untagged from the entry in your books.'
          : 'Removed and reversed the posted entry.',
      );
      await load();
    } catch (err) {
      setLoadError(errorText(err));
    } finally {
      setBusy(false);
    }
  };

  const validateRuleDraft = (draft: RuleDraft): FieldError | null => {
    if (!draft.payeeContains.trim()) return { field: 'payeeContains', message: 'Enter payee text for the rule.' };
    if (!draft.direction) return { field: 'direction', message: 'Choose money in or out.' };
    if (!draft.categoryAccountId) return { field: 'categoryAccountId', message: 'Choose a category.' };
    if (!draft.moneyAccountId) return { field: 'moneyAccountId', message: 'Choose the account.' };
    return null;
  };

  const onCreateRule = async () => {
    if (busy) return;
    setSaved('');
    const err = validateRuleDraft(addRuleDraft);
    if (err) return setAddRuleError(err);
    setBusy(true);
    setAddRuleError(null);
    try {
      await createCategoryRule({
        payeeContains: addRuleDraft.payeeContains.trim(),
        moneyIn: addRuleDraft.direction === 'in',
        categoryAccountId: addRuleDraft.categoryAccountId,
        moneyAccountId: addRuleDraft.moneyAccountId,
      });
      setAddRuleDraft(EMPTY_RULE_DRAFT);
      setAddRuleOpen(false);
      setSaved('Rule saved.');
      await load();
    } catch (error) {
      setAddRuleError({ field: '', message: errorText(error) });
    } finally {
      setBusy(false);
    }
  };

  const startEditRule = (rule: CategoryRuleDto) => {
    setSaved('');
    setDeletingRuleId(null);
    setRuleEditError(null);
    setEditingRuleId(rule.id);
    setRuleEditDraft({
      payeeContains: rule.payeeContains,
      direction: rule.moneyIn ? 'in' : 'out',
      categoryAccountId: rule.categoryAccountId,
      moneyAccountId: rule.moneyAccountId,
    });
  };

  const onSaveRuleEdit = async (ruleId: string) => {
    if (busy) return;
    setSaved('');
    const err = validateRuleDraft(ruleEditDraft);
    if (err) return setRuleEditError(err);
    setBusy(true);
    setRuleEditError(null);
    try {
      await updateCategoryRule(ruleId, {
        payeeContains: ruleEditDraft.payeeContains.trim(),
        moneyIn: ruleEditDraft.direction === 'in',
        categoryAccountId: ruleEditDraft.categoryAccountId,
        moneyAccountId: ruleEditDraft.moneyAccountId,
      });
      setEditingRuleId(null);
      setSaved('Rule saved.');
      await load();
    } catch (error) {
      setRuleEditError({ field: '', message: errorText(error) });
    } finally {
      setBusy(false);
    }
  };

  const onDeleteRule = async (rule: CategoryRuleDto) => {
    if (busy) return;
    setBusy(true);
    setSaved('');
    setLoadError('');
    try {
      await deleteCategoryRule(rule.id);
      setDeletingRuleId(null);
      setEditingRuleId(null);
      setSaved('Rule deleted.');
      await load();
    } catch (err) {
      setLoadError(errorText(err));
    } finally {
      setBusy(false);
    }
  };

  const onMoveRule = async (rule: CategoryRuleDto, up: boolean) => {
    if (busy) return;
    setBusy(true);
    setSaved('');
    setLoadError('');
    try {
      const updated = await moveCategoryRule(rule.id, up);
      setRules(updated);
      setSaved('Rule order updated.');
    } catch (err) {
      setLoadError(errorText(err));
    } finally {
      setBusy(false);
    }
  };

  const due = overview?.due ?? [];
  const entries = overview?.entries ?? [];
  const skipped = overview?.skipped ?? [];
  const recent = overview?.recent ?? [];
  const entriesEmpty = loaded && due.length === 0 && entries.length === 0 && skipped.length === 0 && recent.length === 0;

  return (
    <div className="recurring">
      <p className="recurring-lede">Review what is due, or change how categories are suggested.</p>

      {loadError && (
        <p role="alert" className="note bad">
          {loadError}
        </p>
      )}
      {saved && (
        <p role="status" className="note ok">
          {saved}
        </p>
      )}

      <div className="recurring-tabs" role="tablist" aria-label="Section">
        <button
          type="button"
          role="tab"
          id="recurring-tab-entries"
          aria-selected={tab === 'entries'}
          aria-controls="recurring-panel-entries"
          className="recurring-tab"
          onClick={() => setTab('entries')}
        >
          Repeating entries
        </button>
        <button
          type="button"
          role="tab"
          id="recurring-tab-rules"
          aria-selected={tab === 'rules'}
          aria-controls="recurring-panel-rules"
          className="recurring-tab"
          onClick={() => setTab('rules')}
        >
          Category rules
        </button>
      </div>

      {!loaded && <p className="note">Loading repeating entries and rules…</p>}

      {loaded && tab === 'entries' && (
        <div id="recurring-panel-entries" role="tabpanel" aria-labelledby="recurring-tab-entries" className="recurring">
          {entriesEmpty && (
            <section className="recurring-panel">
              <p className="note">
                {rules.length === 0
                  ? 'No repeating entries or rules yet. Add your first one below.'
                  : 'No repeating entries yet. Add your first one below.'}
              </p>
            </section>
          )}

          <section className="recurring-panel" aria-label="Due now">
            <h2>Due now: {due.length}</h2>
            {due.length === 0 && <p className="note">Nothing is due right now.</p>}
            {due.map((item) => {
              const key = `${item.id}:${item.periodKey}`;
              const isOpen = reviewKey === key && reviewDraft !== null;
              const errorId = `review-err-${key}`;
              const needsPurpose = !household && !item.moneyIn;
              const parsedReviewAmount = reviewDraft ? parseAmount(reviewDraft.amount) : null;
              const entryQuery =
                isOpen && reviewDraft && parsedReviewAmount && reviewDraft.moneyAccountId && reviewDraft.date
                  ? {
                      accountId: reviewDraft.moneyAccountId,
                      amount: item.moneyIn ? parsedReviewAmount : -parsedReviewAmount,
                      date: reviewDraft.date,
                    }
                  : null;

              return (
                <article key={key} className="recurring-card">
                  <h3>
                    {isOpen
                      ? `Review and post: ${item.payee}, $${money(item.amount)}`
                      : `${item.payee}, $${money(item.amount)}`}
                  </h3>
                  {item.daysLate > 0 ? (
                    <p>
                      <span className="pill warn">
                        Due {appDate(item.dueDate)}, {item.daysLate} {item.daysLate === 1 ? 'day' : 'days'} ago
                      </span>
                    </p>
                  ) : (
                    <p>Due {appDate(item.dueDate)}</p>
                  )}

                  {!isOpen && (
                    <div className="recurring-row">
                      <button
                        type="button"
                        className="btn btn-primary"
                        aria-label={`Review and post ${item.payee}`}
                        aria-expanded={false}
                        onClick={() => openReview(item)}
                      >
                        Review and post
                      </button>
                      <button
                        type="button"
                        className="btn btn-quiet"
                        aria-label={`Skip ${item.payee} this time`}
                        disabled={busy}
                        onClick={() => void onSkip(item)}
                      >
                        Skip this time
                      </button>
                    </div>
                  )}

                  {isOpen && reviewDraft && (
                    <form
                      className="recurring-form"
                      noValidate
                      onSubmit={(e) => {
                        e.preventDefault();
                        void onPostDue(item);
                      }}
                    >
                      <div className="recurring-fields">
                        <div className="recurring-field">
                          <label>
                            Date
                            <input
                              type="date"
                              value={reviewDraft.date}
                              onChange={(e) => setReviewDraft((d) => (d ? { ...d, date: e.target.value } : d))}
                              {...invalidProps(reviewError, 'date', errorId)}
                            />
                          </label>
                          {fieldErrorNode(reviewError, 'date', errorId)}
                        </div>

                        <div className="recurring-field">
                          <label>
                            Amount ($)
                            <input
                              type="text"
                              inputMode="decimal"
                              value={reviewDraft.amount}
                              onChange={(e) => setReviewDraft((d) => (d ? { ...d, amount: e.target.value } : d))}
                              {...invalidProps(reviewError, 'amount', errorId)}
                            />
                          </label>
                          {fieldErrorNode(reviewError, 'amount', errorId)}
                        </div>

                        <div className="recurring-field">
                          <label>
                            {item.moneyIn ? 'Paid into' : 'Paid from'}
                            <select
                              value={reviewDraft.moneyAccountId}
                              onChange={(e) => setReviewDraft((d) => (d ? { ...d, moneyAccountId: e.target.value } : d))}
                              {...invalidProps(reviewError, 'moneyAccountId', errorId)}
                            >
                              <option value="">Choose one</option>
                              {moneyAccountsOf(accounts, reviewDraft.moneyAccountId).map((a) => (
                                <option key={a.accountId} value={a.accountId}>
                                  {a.code} {a.name}
                                </option>
                              ))}
                            </select>
                          </label>
                          {fieldErrorNode(reviewError, 'moneyAccountId', errorId)}
                        </div>

                        <div className="recurring-field">
                          <label>
                            Category
                            <select
                              value={reviewDraft.categoryAccountId}
                              onChange={(e) =>
                                setReviewDraft((d) => (d ? { ...d, categoryAccountId: e.target.value } : d))
                              }
                              {...invalidProps(reviewError, 'categoryAccountId', errorId)}
                            >
                              <option value="">Choose one</option>
                              {categoryAccountsOf(accounts, item.moneyIn, reviewDraft.categoryAccountId).map((a) => (
                                <option key={a.accountId} value={a.accountId}>
                                  {a.code} {a.name}
                                </option>
                              ))}
                            </select>
                          </label>
                          {fieldErrorNode(reviewError, 'categoryAccountId', errorId)}
                        </div>

                        {needsPurpose && (
                          <>
                            <div className="recurring-field">
                              <label>
                                Business purpose
                                <input
                                  type="text"
                                  value={reviewDraft.purpose}
                                  onChange={(e) => setReviewDraft((d) => (d ? { ...d, purpose: e.target.value } : d))}
                                  {...invalidProps(reviewError, 'purpose', errorId)}
                                />
                              </label>
                              {fieldErrorNode(reviewError, 'purpose', errorId)}
                            </div>

                            <div className="recurring-field">
                              <label>
                                1099 vendor
                                <select
                                  value={reviewDraft.vendorId}
                                  onChange={(e) => setReviewDraft((d) => (d ? { ...d, vendorId: e.target.value } : d))}
                                >
                                  <option value="">Choose one</option>
                                  {vendors.map((v) => (
                                    <option key={v.id} value={v.id}>
                                      {v.name}
                                    </option>
                                  ))}
                                  <option value="none">Not a 1099 vendor</option>
                                </select>
                              </label>
                            </div>
                          </>
                        )}
                      </div>

                      {item.candidates.length > 0 && (
                        <div>
                          <EntryChoice
                            value={reviewDraft.entry}
                            onChange={(entry) => setReviewDraft((d) => (d ? { ...d, entry } : d))}
                            query={entryQuery}
                          />
                          {fieldErrorNode(reviewError, 'entry', errorId)}
                        </div>
                      )}

                      {item.unpostedExpenseWarning && (
                        <p className="note warn">{item.unpostedExpenseWarning}</p>
                      )}

                      <p className="recurring-footnote">
                        A later bank import is matched to this entry, not added twice.
                        {needsPurpose ? ' Purpose and 1099 vendor checks still run.' : ''}
                      </p>

                      {reviewError && reviewError.field === '' && (
                        <p id={errorId} role="alert" className="err">
                          {reviewError.message}
                        </p>
                      )}

                      <div className="recurring-row">
                        <button type="submit" className="btn btn-primary" disabled={busy}>
                          Post entry
                        </button>
                        <button type="button" className="btn btn-quiet" disabled={busy} onClick={closeReview}>
                          Cancel
                        </button>
                        <button
                          type="button"
                          className="btn btn-quiet"
                          disabled={busy}
                          onClick={() => void onSkip(item)}
                        >
                          Skip this time
                        </button>
                      </div>
                    </form>
                  )}
                </article>
              );
            })}
          </section>

          {skipped.length > 0 && (
            <section className="recurring-panel" aria-label="Skipped">
              <h2>Skipped</h2>
              {skipped.map((item) => (
                <div key={item.occurrenceId} className="recurring-skipped">
                  <p>
                    Skipped {appDate(item.dueDate)} {item.payee}.
                  </p>
                  <button
                    type="button"
                    className="btn btn-quiet"
                    disabled={busy}
                    aria-label={`Undo skip for ${item.payee} (${appDate(item.dueDate)})`}
                    onClick={() => void onUndoSkip(item)}
                  >
                    Undo
                  </button>
                </div>
              ))}
            </section>
          )}

          <section className="recurring-panel" aria-label="Repeating entries">
            <h2>Repeating entries</h2>
            {entries.length > 0 && (
              <table className="recurring-table" role="table">
                <caption>Due first. Nothing posts by itself.</caption>
                <thead role="rowgroup">
                  <tr role="row">
                    <th role="columnheader" scope="col">Payee</th>
                    <th role="columnheader" scope="col">Money</th>
                    <th role="columnheader" scope="col" className="num">Amount</th>
                    <th role="columnheader" scope="col">Category</th>
                    <th role="columnheader" scope="col">Paid from</th>
                    <th role="columnheader" scope="col">Repeats</th>
                    <th role="columnheader" scope="col">Next date</th>
                    <th role="columnheader" scope="col">Actions</th>
                  </tr>
                </thead>
                <tbody role="rowgroup">
                  {entries.map((entry) => (
                    <Fragment key={entry.id}>
                      <tr role="row">
                        <td role="cell" data-label="Payee">{entry.payee}</td>
                        <td role="cell" data-label="Money">{entry.moneyIn ? 'In' : 'Out'}</td>
                        <td role="cell" data-label="Amount" className="num">${money(entry.amount)}</td>
                        <td role="cell" data-label="Category">{accountLabel(accounts, entry.categoryAccountId)}</td>
                        <td role="cell" data-label="Paid from">{accountLabel(accounts, entry.moneyAccountId)}</td>
                        <td role="cell" data-label="Repeats">{formatRepeats(entry.frequency, entry.anchorDate)}</td>
                        <td role="cell" data-label="Next date">{appDate(entry.nextDate)}</td>
                        <td role="cell" data-label="Actions">
                          <span className="recurring-row">
                            <button
                              type="button"
                              className="btn btn-quiet"
                              aria-label={`Edit ${entry.payee}`}
                              onClick={() => startEditEntry(entry)}
                            >
                              Edit
                            </button>
                            <button
                              type="button"
                              className="btn btn-quiet"
                              aria-label={`Stop repeating ${entry.payee}`}
                              onClick={() => {
                                setEditingEntryId(null);
                                setStoppingEntryId(entry.id);
                              }}
                            >
                              Stop repeating
                            </button>
                          </span>
                        </td>
                      </tr>

                      {editingEntryId === entry.id && (
                        <tr role="row">
                          <td role="cell" colSpan={8}>
                            <EntryForm
                              mode="edit"
                              draft={entryEditDraft}
                              error={entryEditError}
                              errorId={`edit-entry-err-${entry.id}`}
                              accounts={accounts}
                              busy={busy}
                              onChange={(patch) => setEntryEditDraft((d) => ({ ...d, ...patch }))}
                              onSubmit={() => void onSaveEntryEdit(entry.id)}
                              onCancel={() => setEditingEntryId(null)}
                              onDelete={() => {
                                setEditingEntryId(null);
                                setStoppingEntryId(entry.id);
                              }}
                            />
                          </td>
                        </tr>
                      )}

                      {stoppingEntryId === entry.id && (
                        <tr role="row">
                          <td role="cell" colSpan={8}>
                            <div className="recurring-confirm" role="group" aria-label={`Stop repeating ${entry.payee}`}>
                              <p>
                                <strong>Stop repeating {entry.payee}?</strong>
                              </p>
                              <p className="note">Posted entries stay.</p>
                              <div className="recurring-row">
                                <button
                                  type="button"
                                  className="btn btn-primary"
                                  disabled={busy}
                                  onClick={() => void onStopEntry(entry)}
                                >
                                  Stop repeating
                                </button>
                                <button
                                  type="button"
                                  className="btn btn-quiet"
                                  disabled={busy}
                                  onClick={() => setStoppingEntryId(null)}
                                >
                                  Keep repeating
                                </button>
                              </div>
                            </div>
                          </td>
                        </tr>
                      )}
                    </Fragment>
                  ))}
                </tbody>
              </table>
            )}

            <button
              type="button"
              className="btn btn-quiet recurring-toggle"
              aria-expanded={addEntryOpen}
              onClick={() => {
                setAddEntryError(null);
                setAddEntryOpen((open) => !open);
              }}
            >
              Add a repeating entry
            </button>

            {addEntryOpen && (
              <EntryForm
                mode="add"
                draft={addEntryDraft}
                error={addEntryError}
                errorId="add-entry-err"
                accounts={accounts}
                busy={busy}
                onChange={(patch) => setAddEntryDraft((d) => ({ ...d, ...patch }))}
                onSubmit={() => void onCreateEntry()}
                onCancel={() => {
                  setAddEntryOpen(false);
                  setAddEntryError(null);
                }}
              />
            )}
          </section>

          {recent.length > 0 && (
            <section className="recurring-panel" aria-label="Recent posted and linked entries">
              <h2>Recent posted and linked entries</h2>
              <p className="note">
                Changing the amount or date reverses the old entry and posts one new one. If the record uses an entry
                already in books, editing only changes the tag; the entry stays.
              </p>

              <table className="recurring-table" role="table">
                <thead role="rowgroup">
                  <tr role="row">
                    <th role="columnheader" scope="col">Due date</th>
                    <th role="columnheader" scope="col">Payee</th>
                    <th role="columnheader" scope="col">Posted date</th>
                    <th role="columnheader" scope="col" className="num">Amount</th>
                    <th role="columnheader" scope="col">Category</th>
                    <th role="columnheader" scope="col">Account</th>
                    <th role="columnheader" scope="col">Status</th>
                    <th role="columnheader" scope="col">Actions</th>
                  </tr>
                </thead>
                <tbody role="rowgroup">
                  {recent.map((occ) => {
                    const needsPurpose = !household && !occ.moneyIn;
                    const errId = `occ-err-${occ.occurrenceId}`;
                    return (
                      <Fragment key={occ.occurrenceId}>
                        <tr role="row">
                          <td role="cell" data-label="Due date">{appDate(occ.dueDate)}</td>
                          <td role="cell" data-label="Payee">{occ.payee}</td>
                          <td role="cell" data-label="Posted date">
                            {occ.postedDate ? appDate(occ.postedDate) : '—'}
                          </td>
                          <td role="cell" data-label="Amount" className="num">${money(occ.amount)}</td>
                          <td role="cell" data-label="Category">{accountLabel(accounts, occ.categoryAccountId)}</td>
                          <td role="cell" data-label="Account">{accountLabel(accounts, occ.moneyAccountId)}</td>
                          <td role="cell" data-label="Status">
                            {occ.reversed ? (
                              <span className="pill warn">Reversed</span>
                            ) : occ.state === 'linked' ? (
                              <span className="pill">Linked</span>
                            ) : (
                              <span className="pill ok">Posted</span>
                            )}
                          </td>
                          <td role="cell" data-label="Actions">
                            <span className="recurring-row">
                              {!occ.reversed && (
                                <button
                                  type="button"
                                  className="btn btn-quiet"
                                  aria-label={`Edit ${occ.payee} (${appDate(occ.dueDate)})`}
                                  onClick={() => startEditOccurrence(occ)}
                                >
                                  Edit
                                </button>
                              )}
                              <button
                                type="button"
                                className="btn btn-quiet"
                                aria-label={`Remove ${occ.payee} (${appDate(occ.dueDate)})`}
                                onClick={() => {
                                  setEditingOccurrenceId(null);
                                  setRemovingOccurrenceId(occ.occurrenceId);
                                }}
                              >
                                Remove
                              </button>
                            </span>
                          </td>
                        </tr>

                        {editingOccurrenceId === occ.occurrenceId && occurrenceDraft && (
                          <tr role="row">
                            <td role="cell" colSpan={8}>
                              <form
                                className="recurring-form"
                                noValidate
                                onSubmit={(e) => {
                                  e.preventDefault();
                                  void onSaveOccurrenceEdit(occ);
                                }}
                              >
                                <div className="recurring-fields">
                                  <div className="recurring-field">
                                    <label>
                                      Date
                                      <input
                                        type="date"
                                        value={occurrenceDraft.date}
                                        onChange={(e) => {
                                          const date = e.target.value;
                                          setOccurrenceDraft((d) => (d ? { ...d, date } : d));
                                        }}
                                        {...invalidProps(occurrenceError, 'date', errId)}
                                      />
                                    </label>
                                    {fieldErrorNode(occurrenceError, 'date', errId)}
                                  </div>

                                  <div className="recurring-field">
                                    <label>
                                      Amount ($)
                                      <input
                                        type="text"
                                        inputMode="decimal"
                                        value={occurrenceDraft.amount}
                                        onChange={(e) => {
                                          const amount = e.target.value;
                                          setOccurrenceDraft((d) => (d ? { ...d, amount } : d));
                                        }}
                                        {...invalidProps(occurrenceError, 'amount', errId)}
                                      />
                                    </label>
                                    {fieldErrorNode(occurrenceError, 'amount', errId)}
                                  </div>

                                  <div className="recurring-field">
                                    <label>
                                      {occ.moneyIn ? 'Paid into' : 'Paid from'}
                                      <select
                                        value={occurrenceDraft.moneyAccountId}
                                        onChange={(e) => {
                                          const moneyAccountId = e.target.value;
                                          setOccurrenceDraft((d) => (d ? { ...d, moneyAccountId } : d));
                                        }}
                                        {...invalidProps(occurrenceError, 'moneyAccountId', errId)}
                                      >
                                        <option value="">Choose one</option>
                                        {moneyAccountsOf(accounts, occurrenceDraft.moneyAccountId).map((a) => (
                                          <option key={a.accountId} value={a.accountId}>
                                            {a.code} {a.name}
                                          </option>
                                        ))}
                                      </select>
                                    </label>
                                    {fieldErrorNode(occurrenceError, 'moneyAccountId', errId)}
                                  </div>

                                  <div className="recurring-field">
                                    <label>
                                      Category
                                      <select
                                        value={occurrenceDraft.categoryAccountId}
                                        onChange={(e) => {
                                          const categoryAccountId = e.target.value;
                                          setOccurrenceDraft((d) => (d ? { ...d, categoryAccountId } : d));
                                        }}
                                        {...invalidProps(occurrenceError, 'categoryAccountId', errId)}
                                      >
                                        <option value="">Choose one</option>
                                        {categoryAccountsOf(accounts, occ.moneyIn, occurrenceDraft.categoryAccountId).map(
                                          (a) => (
                                            <option key={a.accountId} value={a.accountId}>
                                              {a.code} {a.name}
                                            </option>
                                          ),
                                        )}
                                      </select>
                                    </label>
                                    {fieldErrorNode(occurrenceError, 'categoryAccountId', errId)}
                                  </div>

                                  {needsPurpose && (
                                    <>
                                      <div className="recurring-field">
                                        <label>
                                          Business purpose
                                          <input
                                            type="text"
                                            value={occurrenceDraft.purpose}
                                            onChange={(e) => {
                                              const purpose = e.target.value;
                                              setOccurrenceDraft((d) => (d ? { ...d, purpose } : d));
                                            }}
                                            {...invalidProps(occurrenceError, 'purpose', errId)}
                                          />
                                        </label>
                                        {fieldErrorNode(occurrenceError, 'purpose', errId)}
                                      </div>

                                      <div className="recurring-field">
                                        <label>
                                          1099 vendor
                                          <select
                                            value={occurrenceDraft.vendorId}
                                            onChange={(e) => {
                                              const vendorId = e.target.value;
                                              setOccurrenceDraft((d) => (d ? { ...d, vendorId } : d));
                                            }}
                                          >
                                            <option value="">Choose one</option>
                                            {vendors.map((v) => (
                                              <option key={v.id} value={v.id}>
                                                {v.name}
                                              </option>
                                            ))}
                                            <option value="none">Not a 1099 vendor</option>
                                          </select>
                                        </label>
                                      </div>
                                    </>
                                  )}
                                </div>

                                {occurrenceError && occurrenceError.field === '' && (
                                  <p role="alert" className="err">
                                    {occurrenceError.message}
                                  </p>
                                )}

                                <div className="recurring-row">
                                  <button type="submit" className="btn btn-primary" disabled={busy}>
                                    Save changes
                                  </button>
                                  <button
                                    type="button"
                                    className="btn btn-quiet"
                                    disabled={busy}
                                    onClick={() => {
                                      setEditingOccurrenceId(null);
                                      setOccurrenceDraft(null);
                                    }}
                                  >
                                    Cancel
                                  </button>
                                </div>
                              </form>
                            </td>
                          </tr>
                        )}

                        {removingOccurrenceId === occ.occurrenceId && (
                          <tr role="row">
                            <td role="cell" colSpan={8}>
                              <div className="recurring-confirm" role="group" aria-label={`Remove ${occ.payee}`}>
                                <p>
                                  <strong>Remove {occ.payee}?</strong>
                                </p>
                                <p className="note">
                                  {occ.state === 'linked'
                                    ? 'An entry that was already in books is only untagged, never reversed.'
                                    : 'An entry this record posted is reversed once.'}
                                </p>
                                <div className="recurring-row">
                                  <button
                                    type="button"
                                    className="btn btn-primary"
                                    disabled={busy}
                                    onClick={() => void onRemoveOccurrence(occ)}
                                  >
                                    Remove entry
                                  </button>
                                  <button
                                    type="button"
                                    className="btn btn-quiet"
                                    disabled={busy}
                                    onClick={() => setRemovingOccurrenceId(null)}
                                  >
                                    Keep entry
                                  </button>
                                </div>
                              </div>
                            </td>
                          </tr>
                        )}
                      </Fragment>
                    );
                  })}
                </tbody>
              </table>
            </section>
          )}
        </div>
      )}

      {loaded && tab === 'rules' && (
        <div id="recurring-panel-rules" role="tabpanel" aria-labelledby="recurring-tab-rules" className="recurring">
          <section className="recurring-panel" aria-label="Category rules">
            <h2>Category rules</h2>
            <p className="note">
              Your rules beat the last-used suggestion. A rule only suggests: you still confirm, and purpose and 1099
              vendor checks still run.
            </p>

            {rules.length === 0 && <p className="note">No category rules yet. Add your first rule below.</p>}

            {rules.length > 0 && (
              <table className="recurring-table" role="table">
                <caption>Checked from the top. The first match wins.</caption>
                <thead role="rowgroup">
                  <tr role="row">
                    <th role="columnheader" scope="col" className="num">Order</th>
                    <th role="columnheader" scope="col">Payee contains</th>
                    <th role="columnheader" scope="col">Money</th>
                    <th role="columnheader" scope="col">Category</th>
                    <th role="columnheader" scope="col">Paid from</th>
                    <th role="columnheader" scope="col">Came from</th>
                    <th role="columnheader" scope="col">Actions</th>
                  </tr>
                </thead>
                <tbody role="rowgroup">
                  {rules.map((rule) => {
                    const sameGroup = rules.filter((r) => r.learned === rule.learned);
                    const groupIdx = sameGroup.findIndex((r) => r.id === rule.id);
                    const isFirst = groupIdx <= 0;
                    const isLast = groupIdx === sameGroup.length - 1;

                    return (
                      <Fragment key={rule.id}>
                        <tr role="row">
                          <td role="cell" data-label="Order" className="num">{rule.sortOrder}</td>
                          <td role="cell" data-label="Payee contains">{rule.payeeContains}</td>
                          <td role="cell" data-label="Money">{rule.moneyIn ? 'In' : 'Out'}</td>
                          <td role="cell" data-label="Category">{accountLabel(accounts, rule.categoryAccountId)}</td>
                          <td role="cell" data-label="Paid from">{accountLabel(accounts, rule.moneyAccountId)}</td>
                          <td role="cell" data-label="Came from">
                            {rule.learned ? 'Learned from your last choice' : 'You added it'}
                          </td>
                          <td role="cell" data-label="Actions">
                            <span className="recurring-row">
                              <button
                                type="button"
                                className="btn btn-quiet"
                                aria-label={`Move up rule ${rule.sortOrder}`}
                                disabled={busy || isFirst}
                                onClick={() => void onMoveRule(rule, true)}
                              >
                                Move up
                              </button>
                              <button
                                type="button"
                                className="btn btn-quiet"
                                aria-label={`Move down rule ${rule.sortOrder}`}
                                disabled={busy || isLast}
                                onClick={() => void onMoveRule(rule, false)}
                              >
                                Move down
                              </button>
                              <button
                                type="button"
                                className="btn btn-quiet"
                                aria-label={`Edit rule ${rule.sortOrder}`}
                                onClick={() => startEditRule(rule)}
                              >
                                Edit
                              </button>
                              <button
                                type="button"
                                className="btn btn-quiet"
                                aria-label={`Delete rule ${rule.sortOrder}`}
                                onClick={() => {
                                  setEditingRuleId(null);
                                  setDeletingRuleId(rule.id);
                                }}
                              >
                                Delete
                              </button>
                            </span>
                          </td>
                        </tr>

                        {editingRuleId === rule.id && (
                          <tr role="row">
                            <td role="cell" colSpan={7}>
                              <RuleForm
                                mode="edit"
                                draft={ruleEditDraft}
                                error={ruleEditError}
                                errorId={`edit-rule-err-${rule.id}`}
                                accounts={accounts}
                                busy={busy}
                                onChange={(patch) => setRuleEditDraft((d) => ({ ...d, ...patch }))}
                                onSubmit={() => void onSaveRuleEdit(rule.id)}
                                onCancel={() => setEditingRuleId(null)}
                                onDelete={() => {
                                  setEditingRuleId(null);
                                  setDeletingRuleId(rule.id);
                                }}
                              />
                            </td>
                          </tr>
                        )}

                        {deletingRuleId === rule.id && (
                          <tr role="row">
                            <td role="cell" colSpan={7}>
                              <div className="recurring-confirm" role="group" aria-label={`Delete rule ${rule.sortOrder}`}>
                                <p>
                                  <strong>Delete rule?</strong>
                                </p>
                                <p className="note">Entries already posted keep their category.</p>
                                <div className="recurring-row">
                                  <button
                                    type="button"
                                    className="btn btn-primary"
                                    disabled={busy}
                                    onClick={() => void onDeleteRule(rule)}
                                  >
                                    Delete rule
                                  </button>
                                  <button
                                    type="button"
                                    className="btn btn-quiet"
                                    disabled={busy}
                                    onClick={() => setDeletingRuleId(null)}
                                  >
                                    Keep rule
                                  </button>
                                </div>
                              </div>
                            </td>
                          </tr>
                        )}
                      </Fragment>
                    );
                  })}
                </tbody>
              </table>
            )}

            <button
              type="button"
              className={addRuleOpen ? 'btn btn-quiet recurring-toggle' : 'btn btn-primary recurring-toggle'}
              aria-expanded={addRuleOpen}
              onClick={() => {
                setAddRuleError(null);
                setAddRuleOpen((open) => !open);
              }}
            >
              Add a rule
            </button>

            {addRuleOpen && (
              <RuleForm
                mode="add"
                draft={addRuleDraft}
                error={addRuleError}
                errorId="add-rule-err"
                accounts={accounts}
                busy={busy}
                onChange={(patch) => setAddRuleDraft((d) => ({ ...d, ...patch }))}
                onSubmit={() => void onCreateRule()}
                onCancel={() => {
                  setAddRuleOpen(false);
                  setAddRuleError(null);
                }}
              />
            )}
          </section>
        </div>
      )}
    </div>
  );
}
