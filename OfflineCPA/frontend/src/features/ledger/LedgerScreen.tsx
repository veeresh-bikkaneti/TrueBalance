import { appDateTime } from '../../shared/dates';
import { useEffect, useMemo, useState } from 'react';
import { ExamplePanel } from '../../shared/ExamplePanel';
import { JOURNAL_EXAMPLE } from '../../shared/examplePanelData';
import { ApiError, api } from '../../shared/api';
import { yearOutsideBookYear } from '../../shared/postYear';
import {
  BUILT_IN_CODES,
  TEMPLATES,
  blankLines,
  displayBalance,
  equityCodeFor,
  formatBookDate,
  journalMath,
  linesFromTemplate,
  money,
  openingAmountsFrom,
  openingDraft,
  openingEntryIso,
  TEMPLATE_NAMES,
  parseBookDate,
  parseMoney,
  round2,
  type AccountRegister,
  type BalanceRow,
  type ChartAccount,
  type JournalLine,
  type OpeningLine,
  type TemplateId,
  typeLabel,
} from './format';
import { AccountKindPanel } from './AccountKindPanel';
import './ledger.css';

type Tab = 'accounts' | 'register' | 'journal' | 'opening' | 'add';

const TABS: { id: Tab; label: string }[] = [
  { id: 'accounts', label: 'Accounts' },
  { id: 'register', label: 'Register' },
  { id: 'journal', label: 'Journal entry' },
  { id: 'opening', label: 'Opening balances' },
  { id: 'add', label: 'Add account' },
];

const TYPE_ORDER = ['asset', 'liability', 'equity', 'revenue', 'expense'];

interface BookSettings {
  current: { kind: string; taxYear: number } | null;
}

interface SearchFilters {
  from: string;
  to: string;
  amount: string;
  accountId: string;
}

const NO_FILTERS: SearchFilters = { from: '', to: '', amount: '', accountId: '' };

interface SearchHit {
  entryId: string;
  date: string;
  reference: string | null;
  memo: string;
}

const errorText = (error: unknown) =>
  error instanceof ApiError ? error.message : 'Something went wrong. Try again.';

const DRAFT_KEY = 'truebalance.journal.draft';

interface JournalDraft {
  template: TemplateId;
  entryDate: string;
  reference: string;
  memo: string;
  lines: JournalLine[];
}

/** The journal form keeps its draft in sessionStorage, so a nav-away or a reload loses nothing. */
function loadDraft(): JournalDraft | null {
  try {
    const raw = sessionStorage.getItem(DRAFT_KEY);
    if (!raw) return null;
    const parsed = JSON.parse(raw) as Partial<JournalDraft> | null;
    if (!parsed || !Array.isArray(parsed.lines)) return null;
    const lines = parsed.lines.filter(
      (line): line is JournalLine =>
        Boolean(line) &&
        typeof line.key === 'string' &&
        typeof line.accountId === 'string' &&
        typeof line.debit === 'string' &&
        typeof line.credit === 'string' &&
        typeof line.memo === 'string',
    );
    if (lines.length === 0) return null;
    return {
      template:
        parsed.template === 'payroll' || parsed.template === 'owner' || parsed.template === 'depreciation'
          ? parsed.template
          : 'blank',
      entryDate: typeof parsed.entryDate === 'string' ? parsed.entryDate : '',
      reference: typeof parsed.reference === 'string' ? parsed.reference : '',
      memo: typeof parsed.memo === 'string' ? parsed.memo : '',
      lines,
    };
  } catch {
    return null;
  }
}

/** A draft with nothing typed in it is not stored; dropping the key is how a posted entry clears it. */
function isBlankDraft(draft: JournalDraft): boolean {
  return (
    draft.template === 'blank' &&
    draft.entryDate.trim() === '' &&
    draft.reference.trim() === '' &&
    draft.memo.trim() === '' &&
    draft.lines.every(
      (line) => line.accountId === '' && line.debit.trim() === '' && line.credit.trim() === '' && line.memo.trim() === '',
    )
  );
}

export function LedgerScreen() {
  const [tab, setTab] = useState<Tab>('accounts');
  const [phase, setPhase] = useState<'loading' | 'ready' | 'error'>('loading');
  const [loadError, setLoadError] = useState('');
  const [accounts, setAccounts] = useState<ChartAccount[]>([]);
  const [balances, setBalances] = useState<BalanceRow[]>([]);
  const [bookYear, setBookYear] = useState<number | null>(null);
  const [kind, setKind] = useState<string | null>(null);
  const [showHidden, setShowHidden] = useState(false);
  const [accountId, setAccountId] = useState('');
  const [register, setRegister] = useState<AccountRegister | null>(null);
  const [registerError, setRegisterError] = useState('');
  const [reversingId, setReversingId] = useState<string | null>(null);
  const [reason, setReason] = useState('');
  const [query, setQuery] = useState('');
  const [filters, setFilters] = useState<SearchFilters>(NO_FILTERS);
  const [reversalDate, setReversalDate] = useState('');
  const [hits, setHits] = useState<SearchHit[] | null>(null);
  const [actionError, setActionError] = useState('');
  const [savedDraft] = useState(loadDraft);
  const [template, setTemplate] = useState<TemplateId>(savedDraft?.template ?? 'blank');
  const [entryDate, setEntryDate] = useState(savedDraft?.entryDate ?? '');
  const [reference, setReference] = useState(savedDraft?.reference ?? '');
  const [memo, setMemo] = useState(savedDraft?.memo ?? '');
  const [lines, setLines] = useState<JournalLine[]>(savedDraft?.lines ?? blankLines);
  const [openingAmounts, setOpeningAmounts] = useState<Record<string, string>>({});
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    const draft: JournalDraft = { template, entryDate, reference, memo, lines };
    if (isBlankDraft(draft)) {
      sessionStorage.removeItem(DRAFT_KEY);
      return;
    }
    sessionStorage.setItem(DRAFT_KEY, JSON.stringify(draft));
  }, [template, entryDate, reference, memo, lines]);

  useEffect(() => {
    let active = true;
    Promise.all([
      api<ChartAccount[]>('/ledger/accounts'),
      api<BalanceRow[]>('/ledger/balances'),
      api<BookSettings>('/books/settings').catch(() => null),
      // No catch: with the posted figures missing, posting again would silently drop them.
      api<{ lines: OpeningLine[] }>('/ledger/opening-balances'),
    ])
      .then(([nextAccounts, nextBalances, books, opening]) => {
        if (!active) return;
        setAccounts(nextAccounts);
        setBalances(nextBalances);
        setOpeningAmounts(openingAmountsFrom(nextAccounts, opening.lines));
        setBookYear(books?.current?.taxYear ?? null);
        setKind(books?.current?.kind ?? null);
        const first = nextAccounts.find((account) => account.isActive) ?? nextAccounts[0];
        if (first) setAccountId(first.accountId);
        setPhase('ready');
      })
      .catch((error: unknown) => {
        if (!active) return;
        setLoadError(errorText(error));
        setPhase('error');
      });
    return () => {
      active = false;
    };
  }, []);

  useEffect(() => {
    if (phase !== 'ready' || !accountId) return undefined;
    let active = true;
    setRegister(null);
    setRegisterError('');
    api<AccountRegister>(`/ledger/accounts/${accountId}/register`)
      .then((data) => {
        if (active) setRegister(data);
      })
      .catch((error: unknown) => {
        if (active) setRegisterError(errorText(error));
      });
    return () => {
      active = false;
    };
  }, [phase, accountId]);

  const balanceById = useMemo(() => {
    const map = new Map<string, number>();
    for (const row of balances) map.set(row.accountId, row.balance);
    return map;
  }, [balances]);

  const math = journalMath(lines);
  const selected = accounts.find((account) => account.accountId === accountId) ?? null;

  /** BG-133: one way to reload the register, so a post and a reversal cannot disagree about it. */
  const reloadRegister = async () => {
    if (!accountId) return;
    const fresh = await api<AccountRegister>(`/ledger/accounts/${accountId}/register`);
    setRegister(fresh);
  };

  const reloadBalances = async () => {
    const [nextAccounts, nextBalances] = await Promise.all([
      api<ChartAccount[]>('/ledger/accounts'),
      api<BalanceRow[]>('/ledger/balances'),
    ]);
    setAccounts(nextAccounts);
    setBalances(nextBalances);
  };

  const postJournal = async () => {
    const iso = parseBookDate(entryDate, bookYear);
    if (!iso || !math.ready) return;
    setBusy(true);
    setActionError('');
    const bodyLines = lines.flatMap((line) => {
      const debit = parseMoney(line.debit) ?? 0;
      const credit = parseMoney(line.credit) ?? 0;
      if (!line.accountId || (debit === 0 && credit === 0)) return [];
      return [{ accountId: line.accountId, debit, credit, memo: line.memo || null }];
    });
    try {
      const created = await api<{ id: string }>('/ledger/entries', {
        method: 'POST',
        body: {
          date: iso,
          memo: memo.trim() || 'Journal entry',
          lines: bodyLines,
          reference: reference.trim() || null,
        },
      });
      await api(`/ledger/entries/${created.id}/post`, { method: 'POST' });
      setLines(blankLines());
      setTemplate('blank');
      setEntryDate('');
      setReference('');
      setMemo('');
      // BG-133: the new row appears without picking the account again.
      await reloadRegister();
      await reloadBalances();
    } catch (error) {
      setActionError(`${errorText(error)} Could not save the entry. Nothing was posted.`);
    } finally {
      setBusy(false);
    }
  };

  const reverse = async () => {
    if (!reversingId || reason.trim() === '' || !register) return;
    const row = register.rows.find((item) => item.entryId === reversingId);
    const date = parseBookDate(reversalDate, bookYear);
    if (!row || !date || date < row.date) return;
    setBusy(true);
    setActionError('');
    try {
      await api(`/ledger/entries/${reversingId}/reverse`, {
        method: 'POST',
        body: { reversalDate: date, memo: reason.trim() },
      });
      setReason('');
      setReversingId(null);
      await reloadRegister();
      await reloadBalances();
    } catch (error) {
      setActionError(errorText(error));
    } finally {
      setBusy(false);
    }
  };

  const findEntries = async () => {
    const text = query.trim();
    const from = filters.from.trim() ? parseBookDate(filters.from, bookYear) : '';
    const to = filters.to.trim() ? parseBookDate(filters.to, bookYear) : '';
    const amount = filters.amount.trim() ? parseMoney(filters.amount) : '';
    // A filter we can't read must stop the search: dropping it would show more than was asked for.
    if (from === null || to === null || amount === null) {
      setHits(null);
      setActionError('Type dates like Jan 3 and amounts like 25.00.');
      return;
    }
    setActionError('');
    // The box says memo or reference, so ask for both. References often have spaces.
    const params = new URLSearchParams();
    if (text) params.set('text', text);
    if (from) params.set('from', from);
    if (to) params.set('to', to);
    if (amount !== '') params.set('amount', String(amount));
    if (filters.accountId) params.set('accountId', filters.accountId);
    if (!params.toString()) {
      setHits(null);
      return;
    }
    try {
      setHits(await api<SearchHit[]>(`/ledger/entries/search?${params.toString()}`));
    } catch (error) {
      setActionError(errorText(error));
    }
  };

  const applyTemplate = (id: TemplateId) => {
    setTemplate(id);
    setActionError('');
    if (id === 'blank') {
      setLines(blankLines());
      setMemo('');
      return;
    }
    const spec = TEMPLATES[id][kind ?? ''];
    if (!spec) return;
    setLines(linesFromTemplate(spec, accounts));
    setMemo(TEMPLATE_NAMES[id]);
  };

  const postOpening = async () => {
    const equity = openingEquity(accounts, kind);
    if (!equity || !bookYear) return;
    const drafted = openingDraft(accounts, openingAmounts, equity.accountId);
    if (!drafted.ok) return;
    setBusy(true);
    setActionError('');
    try {
      await api('/ledger/opening-balances', { method: 'POST', body: { lines: drafted.lines } });
      await reloadBalances();
    } catch (error) {
      setActionError(errorText(error));
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="ledger">
      <div className="ledger-tabs" role="tablist" aria-label="Ledger">
        {TABS.map((item) => (
          <button
            key={item.id}
            type="button"
            role="tab"
            className="ledger-tab"
            aria-selected={tab === item.id}
            onClick={() => setTab(item.id)}
          >
            {item.label}
          </button>
        ))}
      </div>

      {phase === 'loading' && <p className="ledger-note">Loading the books.</p>}
      {phase === 'error' && (
        <p role="alert">
          <b>Error.</b> {loadError}
        </p>
      )}
      {actionError && phase === 'ready' && <p role="alert">{actionError}</p>}

      {phase === 'ready' && tab === 'accounts' && (
        <>
          <AccountsTab
            accounts={accounts}
            balanceById={balanceById}
            showHidden={showHidden}
            onToggle={() => setShowHidden((current) => !current)}
          />
          <AccountKindPanel onSaved={reloadBalances} />
        </>
      )}
      {phase === 'ready' && tab === 'register' && (
        <RegisterTab
          accounts={accounts.filter((account) => account.isActive)}
          accountId={accountId}
          selected={selected}
          register={register}
          registerError={registerError}
          bookYear={bookYear}
          balanceById={balanceById}
          reversingId={reversingId}
          reason={reason}
          busy={busy}
          query={query}
          hits={hits}
          filters={filters}
          onFilters={setFilters}
          reversalDate={reversalDate}
          onReversalDate={setReversalDate}
          onAccount={setAccountId}
          onReverse={(id) => {
            const target = register?.rows.find((item) => item.entryId === id);
            setReversalDate(target ? formatBookDate(target.date, bookYear) : '');
            setReversingId(id);
            setReason('');
            setActionError('');
          }}
          onReason={setReason}
          onConfirm={() => void reverse()}
          onQuery={setQuery}
          onFind={() => void findEntries()}
        />
      )}
      {phase === 'ready' && tab === 'journal' && (
        <JournalTab
          accounts={accounts.filter((account) => account.isActive)}
          kind={kind}
          template={template}
          entryDate={entryDate}
          reference={reference}
          memo={memo}
          lines={lines}
          math={math}
          busy={busy}
          onTemplate={applyTemplate}
          onDate={setEntryDate}
          onReference={setReference}
          onMemo={setMemo}
          onLines={setLines}
          onPost={() => void postJournal()}
          dateOk={parseBookDate(entryDate, bookYear) !== null}
          postsToYear={postsToYear(entryDate, bookYear)}
        />
      )}
      {phase === 'ready' && tab === 'opening' && (
        <OpeningTab
          accounts={accounts}
          kind={kind}
          bookYear={bookYear}
          amounts={openingAmounts}
          busy={busy}
          onAmount={(id, value) => setOpeningAmounts((current) => ({ ...current, [id]: value }))}
          onPost={() => void postOpening()}
        />
      )}
      {phase === 'ready' && tab === 'add' && <AddAccountTab accounts={accounts} onSaved={reloadBalances} />}
    </div>
  );
}

function AccountsTab({
  accounts,
  balanceById,
  showHidden,
  onToggle,
}: {
  accounts: ChartAccount[];
  balanceById: Map<string, number>;
  showHidden: boolean;
  onToggle: () => void;
}) {
  const shown = accounts.filter((account) => showHidden || account.isActive);
  if (accounts.length === 0) {
    return (
      <section>
        <h2>Accounts</h2>
        <p>Empty books: no accounts yet. Nothing to post.</p>
      </section>
    );
  }

  const totals = new Map<string, number>();
  for (const account of shown) {
    const signed = balanceById.get(account.accountId) ?? 0;
    const shown = displayBalance(account.type, signed);
    totals.set(account.type, round2((totals.get(account.type) ?? 0) + shown));
  }
  const asset = totals.get('asset') ?? 0;
  const liability = totals.get('liability') ?? 0;
  const equity = totals.get('equity') ?? 0;
  const income = totals.get('revenue') ?? 0;
  const expense = totals.get('expense') ?? 0;
  const difference = round2(asset - liability - equity - income + expense);

  return (
    <section>
      <h2>Accounts</h2>
      <p className="ledger-lede">
        Balances are positive in the normal direction for that type. Hidden accounts stay out until you ask for them.
      </p>
      <label className="ledger-tick">
        <input type="checkbox" checked={showHidden} onChange={onToggle} />
        Show hidden accounts
      </label>
      <div className="ledger-table-wrap">
        <table className="ledger-table">
          <thead>
            <tr>
              <th>Code</th>
              <th>Name</th>
              <th className="num">Balance</th>
              <th>Notes</th>
            </tr>
          </thead>
          <tbody>
            {TYPE_ORDER.map((type) => {
              const rows = shown.filter((account) => account.type === type);
              if (rows.length === 0) return null;
              return (
                <TypeBlock key={type} type={type} rows={rows} total={totals.get(type) ?? 0} balanceById={balanceById} />
              );
            })}
          </tbody>
        </table>
      </div>
      <p className="ledger-banner">
        <span>
          Assets {money(asset)} minus liabilities {money(liability)} minus equity {money(equity)} minus income {money(income)} plus expenses {money(expense)}. <b>Difference {money(difference)}</b>
        </span>
      </p>
    </section>
  );
}

function TypeBlock({
  type,
  rows,
  total,
  balanceById,
}: {
  type: string;
  rows: ChartAccount[];
  total: number;
  balanceById: Map<string, number>;
}) {
  const label = typeLabel(type);
  return (
    <>
      <tr className="group">
        <td colSpan={4}>{label}</td>
      </tr>
      {rows.map((account) => {
        const builtIn = BUILT_IN_CODES.has(account.code);
        const signed = balanceById.get(account.accountId) ?? 0;
        return (
          <tr key={account.accountId}>
            <td className="num">{account.code}</td>
            <td>
              {account.name}
              {builtIn && <span className="ledger-pill info">Built in</span>}
              {!account.isActive && <span className="ledger-pill">Hidden</span>}
            </td>
            <td className="num">{money(displayBalance(account.type, signed))}</td>
            <td>{!account.isActive ? 'Hidden' : builtIn ? 'Cannot delete' : ''}</td>
          </tr>
        );
      })}
      <tr className="total">
        <td />
        <td>{label} total</td>
        <td className="num">{money(total)}</td>
        <td />
      </tr>
    </>
  );
}

function RegisterTab({
  accounts,
  accountId,
  selected,
  register,
  registerError,
  bookYear,
  balanceById,
  reversingId,
  reason,
  busy,
  query,
  hits,
  onAccount,
  onReverse,
  onReason,
  onConfirm,
  onQuery,
  onFind,
  filters,
  onFilters,
  reversalDate,
  onReversalDate,
}: {
  filters: SearchFilters;
  onFilters: (value: SearchFilters) => void;
  reversalDate: string;
  onReversalDate: (value: string) => void;
  accounts: ChartAccount[];
  accountId: string;
  selected: ChartAccount | null;
  register: AccountRegister | null;
  registerError: string;
  bookYear: number | null;
  balanceById: Map<string, number>;
  reversingId: string | null;
  reason: string;
  busy: boolean;
  query: string;
  hits: SearchHit[] | null;
  onAccount: (id: string) => void;
  onReverse: (id: string) => void;
  onReason: (value: string) => void;
  onConfirm: () => void;
  onQuery: (value: string) => void;
  onFind: () => void;
}) {
  const [sortOrder, setSortOrder] = useState<'default' | 'oldest' | 'newest'>('default');
  const rows = register?.rows ?? [];
  const isDescending = rows.length >= 2 && rows[0].date > rows[rows.length - 1].date;
  const chronoRows = isDescending ? [...rows].reverse() : rows;
  const displayRows =
    sortOrder === 'oldest' ? chronoRows : sortOrder === 'newest' ? [...chronoRows].reverse() : rows;
  const figure = (signed: number) => (selected ? displayBalance(selected.type, signed) : signed);
  const reversed = new Set(
    rows.map((row) => row.reversesEntryId).filter((id): id is string => Boolean(id)),
  );
  const latestRow = chronoRows.length > 0 ? chronoRows[chronoRows.length - 1] : null;
  const endingSigned = latestRow ? latestRow.balance : register?.openingBalance ?? 0;
  const ending = figure(endingSigned);
  const accountSigned = selected ? balanceById.get(selected.accountId) ?? 0 : 0;
  const matches = selected ? round2(displayBalance(selected.type, accountSigned)) === round2(ending) : false;
  const reversing = rows.find((row) => row.entryId === reversingId) ?? null;
  const reversalIso = parseBookDate(reversalDate, bookYear);
  const dateOk = reversing !== null && reversalIso !== null && reversalIso >= reversing.date;

  return (
    <section>
      <h2>{selected ? `Register · ${selected.name} ${selected.code}` : 'Register'}</h2>
      <p className="ledger-lede">
        The running balance starts from the opening balance. Use Reverse on a posted row. The new entry links back to that row.
      </p>
      <div className="ledger-fields">
        <label className="ledger-field">
          Account
          <select value={accountId} onChange={(event) => onAccount(event.target.value)}>
            {accounts.map((account) => (
              <option key={account.accountId} value={account.accountId}>
                {account.code} {account.name}
              </option>
            ))}
          </select>
        </label>
        <label className="ledger-field">
          Find
          <input type="text" value={query} onChange={(event) => onQuery(event.target.value)} placeholder="Payee, memo, or reference" />
        </label>
        <label className="ledger-field">
          From date
          <input type="text" value={filters.from} onChange={(event) => onFilters({ ...filters, from: event.target.value })} placeholder="Jan 3" />
        </label>
        <label className="ledger-field">
          To date
          <input type="text" value={filters.to} onChange={(event) => onFilters({ ...filters, to: event.target.value })} placeholder="Mar 31" />
        </label>
        <label className="ledger-field">
          Exact amount
          <input type="text" inputMode="decimal" value={filters.amount} onChange={(event) => onFilters({ ...filters, amount: event.target.value })} placeholder="25.00" />
        </label>
        <label className="ledger-field">
          In account
          <select value={filters.accountId} onChange={(event) => onFilters({ ...filters, accountId: event.target.value })}>
            <option value="">Any account</option>
            {accounts.map((account) => (
              <option key={account.accountId} value={account.accountId}>
                {account.code} {account.name}
              </option>
            ))}
          </select>
        </label>
        <button type="button" className="btn btn-quiet" onClick={onFind}>Find</button>
      </div>
      {register && (
        <div className="ledger-bar">
          <p className="ledger-banner">
            <span>Opening balance <b>{money(figure(register.openingBalance))}</b></span>
          </p>
          <label className="ledger-field">
            Sort order
            <select
              aria-label="Sort order"
              value={sortOrder}
              onChange={(event) => setSortOrder(event.target.value as 'default' | 'oldest' | 'newest')}
            >
              <option value="default">Server order</option>
              <option value="oldest">Oldest first</option>
              <option value="newest">Newest first</option>
            </select>
          </label>
        </div>
      )}
      {registerError && <p role="alert">{registerError}</p>}
      {!register && !registerError && selected && <p className="ledger-note">Loading the register.</p>}
      {register && (
        <div className="ledger-table-wrap">
          <table className="ledger-table">
            <thead>
              <tr>
                <th>Date</th>
                <th>Posted at</th>
                <th>Reference</th>
                <th>Payee or memo</th>
                <th className="num">Debit</th>
                <th className="num">Credit</th>
                <th className="num">Balance</th>
                <th scope="col"><span className="vh">Actions</span></th>
              </tr>
            </thead>
            <tbody>
              {displayRows.map((row) => {
                const target = rows.find((item) => item.entryId === row.reversesEntryId);
                return (
                  <tr key={`${row.entryId}-${row.balance}`}>
                    <td className="date">{formatBookDate(row.date, bookYear)}</td>
                    <td className="mono ledger-note">{row.postedAtUtc ? appDateTime(row.postedAtUtc) : 'before tracking'}</td>
                    <td>{row.reference ?? ''}</td>
                    <td>{row.memo}</td>
                    <td className="num">{row.debit === null ? '' : money(row.debit)}</td>
                    <td className="num">{row.credit === null ? '' : money(row.credit)}</td>
                    <td className="num">{money(figure(row.balance))}</td>
                    <td>
                      {row.reversesEntryId && (
                        <span className="ledger-pill info">Links to {target?.reference ?? 'the original entry'}</span>
                      )}
                      {reversed.has(row.entryId) && <span className="ledger-pill warn">Reversed</span>}
                      {!row.reversesEntryId && !reversed.has(row.entryId) && (
                        <button type="button" className="btn btn-quiet btn-sm" onClick={() => onReverse(row.entryId)}>
                          Reverse entry
                        </button>
                      )}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
      {reversing && (
        <div className="ledger-box">
          <header>
            <h3>Reverse {reversing.reference ?? 'entry'}</h3>
            {/* BG-133: the hint clears the moment a reason is typed, like every other field hint. */}
            {reason.trim() === '' && <span className="ledger-pill warn">Reason required</span>}
          </header>
          <div className="ledger-pad">
            <p className="ledger-note">
              The original stays. The new entry links back to it, on the date you pick.
            </p>
            <label className="ledger-field">
              Reversal date
              <input type="text" value={reversalDate} onChange={(event) => onReversalDate(event.target.value)} />
            </label>
            {!dateOk && <p className="ledger-note">Type a date like Jan 3, on or after the original entry.</p>}
            <label className="ledger-field">
              Reason
              <textarea value={reason} onChange={(event) => onReason(event.target.value)} placeholder="Why this entry should be reversed" />
            </label>
            <div className="ledger-bar">
              <span className="ledger-note">Type a reason. Confirm reversal stays off until that box has text.</span>
              <button type="button" className="btn btn-primary" disabled={reason.trim() === '' || !dateOk || busy} onClick={onConfirm}>
                Confirm reversal
              </button>
            </div>
          </div>
        </div>
      )}
      {register && (
        <p className="ledger-note">
          Ending balance {money(ending)}{matches && selected ? ` matches the ${selected.name} account.` : '.'}
        </p>
      )}
      {hits && (
        <div className="ledger-table-wrap">
          <table className="ledger-table">
            <caption className="ledger-note">Matching entries</caption>
            <thead>
              <tr>
                <th>Date</th>
                <th>Reference</th>
                <th>Payee or memo</th>
              </tr>
            </thead>
            <tbody>
              {hits.map((hit) => (
                <tr key={hit.entryId}>
                  <td className="date">{formatBookDate(hit.date, bookYear)}</td>
                  <td>{hit.reference ?? ''}</td>
                  <td>{hit.memo}</td>
                </tr>
              ))}
              {hits.length === 0 && (
                <tr>
                  <td colSpan={3}>No matching entries.</td>
                </tr>
              )}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}

function JournalTab({
  accounts,
  kind,
  template,
  entryDate,
  reference,
  memo,
  lines,
  math,
  busy,
  dateOk,
  postsToYear,
  onTemplate,
  onDate,
  onReference,
  onMemo,
  onLines,
  onPost,
}: {
  accounts: ChartAccount[];
  kind: string | null;
  template: TemplateId;
  entryDate: string;
  reference: string;
  memo: string;
  lines: JournalLine[];
  math: ReturnType<typeof journalMath>;
  busy: boolean;
  dateOk: boolean;
  /** The year the entry posts to when it is not the book year (BG-183). */
  postsToYear: number | null;
  onTemplate: (id: TemplateId) => void;
  onDate: (value: string) => void;
  onReference: (value: string) => void;
  onMemo: (value: string) => void;
  onLines: (lines: JournalLine[]) => void;
  onPost: () => void;
}) {
  const update = (key: string, patch: Partial<JournalLine>) => {
    onLines(lines.map((line) => (line.key === key ? { ...line, ...patch } : line)));
  };
  const note = `Debits ${money(math.debits)} · Credits ${money(math.credits)} · Difference ${money(math.difference)}`;
  const postOff = !math.ready || !dateOk || busy;

  return (
    <section>
      <div className="ledger-bar">
        <div>
          <h2>Journal entry</h2>
          <p className="ledger-lede">Pick a template. The difference has to reach $0.00 before Post turns on.</p>
        </div>
        <div className="ledger-switch" role="group" aria-label="Templates">
          {(['blank', 'payroll', 'owner', 'depreciation'] as const).filter((id) => id === 'blank' || TEMPLATES[id][kind ?? '']).map((id) => (
            <button
              key={id}
              type="button"
              className="btn btn-quiet btn-sm"
              aria-current={template === id ? 'page' : 'false'}
              onClick={() => onTemplate(id)}
            >
              {id === 'blank' ? 'Blank' : TEMPLATE_NAMES[id]}
            </button>
          ))}
        </div>
      </div>
      <ExamplePanel spec={JOURNAL_EXAMPLE} />
      <div className="ledger-fields">
        <label className="ledger-field">
          Date
          <input type="text" value={entryDate} onChange={(event) => onDate(event.target.value)} placeholder="Jan 3" />
          {entryDate.trim() !== '' && !dateOk && (
            <span className="ledger-note">Use a date like Jan 31 2026 or 2026-01-31</span>
          )}
          {postsToYear !== null && (
            <span className="ledger-flag warn">This posts to {postsToYear}</span>
          )}
        </label>
        <label className="ledger-field">
          Reference (source document)
          <input type="text" value={reference} onChange={(event) => onReference(event.target.value)} placeholder="Pay stub or receipt number" />
        </label>
        <label className="ledger-field">
          Memo
          <input type="text" aria-label="Entry memo" value={memo} onChange={(event) => onMemo(event.target.value)} placeholder="What this entry is for" />
        </label>
      </div>
      <div className="ledger-table-wrap">
        <table className="ledger-table">
          <thead>
            <tr>
              <th>Account</th>
              <th className="num">Debit</th>
              <th className="num">Credit</th>
              <th>Memo</th>
            </tr>
          </thead>
          <tbody>
            {lines.map((line) => (
              <tr key={line.key}>
                <td>
                  <select aria-label="Account" value={line.accountId} onChange={(event) => update(line.key, { accountId: event.target.value })}>
                    <option value="">Not chosen</option>
                    {accounts.map((account) => (
                      <option key={account.accountId} value={account.accountId}>
                        {account.code} {account.name}
                      </option>
                    ))}
                  </select>
                </td>
                <td className="num">
                  <input
                    type="text"
                    aria-label="Debit"
                    aria-invalid={math.invalidFields.includes(`${line.key}:debit`)}
                    value={line.debit}
                    onChange={(event) => update(line.key, { debit: event.target.value })}
                  />
                </td>
                <td className="num">
                  <input
                    type="text"
                    aria-label="Credit"
                    aria-invalid={math.invalidFields.includes(`${line.key}:credit`)}
                    value={line.credit}
                    onChange={(event) => update(line.key, { credit: event.target.value })}
                  />
                </td>
                <td>
                  <input type="text" aria-label="Memo" value={line.memo} onChange={(event) => update(line.key, { memo: event.target.value })} />
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <button
        type="button"
        className="btn btn-quiet"
        onClick={() => onLines([...lines, { key: `n${lines.length}-${Date.now()}`, accountId: '', debit: '', credit: '', memo: '' }])}
      >
        Add a line
      </button>
      {template !== 'blank' && (
        <p className="ledger-callout">Sample figures. Replace every amount with your own before you post.</p>
      )}
      {template === 'payroll' && (
        <p className="ledger-callout">
          TrueBalance records the amounts you enter. It does not compute withholding or file payroll forms.
          {kind === 's-corporation' && ' Officer pay goes to Compensation of Officers, not Salaries and Wages.'}
        </p>
      )}
      {math.errors.length > 0 && (
        <p className="ledger-flag bad" role="alert">
          {math.errors.join(' ')}
        </p>
      )}
      <div className="ledger-bar">
        <span className="ledger-note">
          {note}{math.difference !== 0 || math.errors.length > 0 ? '. Post stays off until valid and the difference is $0.00.' : ''}
        </span>
        <button type="button" className="btn btn-primary" disabled={postOff} onClick={onPost}>
          Post
        </button>
      </div>
    </section>
  );
}

/**
 * BG-183: the year a readable journal date posts to, when it is not the book year.
 * A prior-year date into an unlocked year is allowed, but the form names the year
 * before Post so the entry never posts silently into another year.
 */
function postsToYear(entryDate: string, bookYear: number | null): number | null {
  return yearOutsideBookYear(parseBookDate(entryDate, bookYear), bookYear);
}

function openingEquity(accounts: readonly ChartAccount[], kind: string | null): ChartAccount | null {
  const code = equityCodeFor(kind);
  if (code) return accounts.find((account) => account.code === code) ?? null;
  return accounts.find((account) => account.code === '3000') ?? accounts.find((account) => account.code === '3100') ?? null;
}

function OpeningTab({
  accounts,
  kind,
  bookYear,
  amounts,
  busy,
  onAmount,
  onPost,
}: {
  accounts: ChartAccount[];
  kind: string | null;
  bookYear: number | null;
  amounts: Record<string, string>;
  busy: boolean;
  onAmount: (id: string, value: string) => void;
  onPost: () => void;
}) {
  const equity = openingEquity(accounts, kind);
  // BG-203: a minus amount is a credit balance, so the person says yes to it instead of the
  // sign flipping quietly. Any amount edit asks again.
  const [creditConfirmed, setCreditConfirmed] = useState(false);
  const start = bookYear ? formatBookDate(`${bookYear}-01-01`, bookYear) : '';
  const entryIso = bookYear ? openingEntryIso(bookYear) : '';
  const entryLabel = entryIso ? formatBookDate(entryIso, bookYear) : '';
  const items = accounts.filter((account) => account.isActive && (account.type === 'asset' || account.type === 'liability'));
  const draft = equity ? openingDraft(accounts, amounts, equity.accountId) : null;
  const byId = new Map(accounts.map((account) => [account.accountId, account]));
  const negativeNames = items
    .filter((account) => (parseMoney((amounts[account.accountId] ?? '').trim() || '0') ?? 0) < 0)
    .map((account) => `${account.code} ${account.name}`);
  const needsCreditConfirm = negativeNames.length > 0;

  return (
    <section>
      <h2>Opening balances</h2>
      <p className="ledger-lede">
        Books start {start || 'the first day of the year'}. One journal entry is dated the day before, against Opening balance equity. Running it again reverses the earlier opening entry first.
      </p>
      <div className="ledger-fields">
        <label className="ledger-field">
          Start date
          <input type="text" value={start} readOnly />
        </label>
        <label className="ledger-field">
          Entry date
          <input type="text" value={entryLabel} readOnly />
        </label>
        <label className="ledger-field">
          Reference
          <input type="text" value="JE-OB" readOnly />
        </label>
      </div>
      <div className="ledger-stack">
        <div className="ledger-table-wrap">
          <table className="ledger-table">
            <thead>
              <tr>
                <th>Item</th>
                <th className="num">Amount</th>
              </tr>
            </thead>
            <tbody>
              {items.map((account) => (
                <tr key={account.accountId}>
                  <td>{account.name}</td>
                  <td className="num">
                    <input
                      type="text"
                      aria-label={`Amount for ${account.name}`}
                      aria-invalid={draft?.unreadable.includes(account.accountId) ?? false}
                      value={amounts[account.accountId] ?? ''}
                      onChange={(event) => {
                        setCreditConfirmed(false);
                        onAmount(account.accountId, event.target.value);
                      }}
                    />
                  </td>
                </tr>
              ))}
              <tr className="total">
                <td>{equity ? `Equity · ${equity.name}` : 'Opening balance equity'}</td>
                <td className="num">{money(displayBalance('equity', draft?.lines.find((line) => line.accountId === equity?.accountId)?.amount ?? 0) || 0)}</td>
              </tr>
            </tbody>
          </table>
        </div>
        <div className="ledger-table-wrap">
          <table className="ledger-table">
            <thead>
              <tr>
                <th>Account</th>
                <th className="num">Debit</th>
                <th className="num">Credit</th>
              </tr>
            </thead>
            <tbody>
              {(draft?.lines ?? []).map((line) => {
                const account = byId.get(line.accountId);
                return (
                  <tr key={line.accountId}>
                    <td>{account ? `${account.code} ${account.name}` : line.accountId}</td>
                    <td className="num">{line.amount > 0 ? money(line.amount) : ''}</td>
                    <td className="num">{line.amount < 0 ? money(-line.amount) : ''}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      </div>
      {(draft?.unreadable.length ?? 0) > 0 && (
        <p className="ledger-flag warn" role="alert">
          Invalid amount (use numbers with at most 2 decimal places): {draft?.unreadable.map((id) => byId.get(id)?.name).join(', ')}. Fix or clear it before you post.
        </p>
      )}
      <p className="ledger-banner">
        <span>
          Debits {money(draft?.debits ?? 0)} · Credits {money(draft?.credits ?? 0)} · <b>Difference {money(round2((draft?.debits ?? 0) - (draft?.credits ?? 0)))}</b>
        </span>
      </p>
      {entryLabel && (
        <p className="ledger-flag warn">
          Run this again and TrueBalance reverses JE-OB, dated {entryLabel}, before it posts the new opening entry.
        </p>
      )}
      {needsCreditConfirm && (
        <p className="ledger-flag warn">
          A minus amount means that account starts with a credit balance, so TrueBalance posts the
          opposite side against {equity ? equity.name : 'Opening balance equity'}: {negativeNames.join(', ')}.
          {' '}
          <label>
            <input
              type="checkbox"
              aria-label="Yes, that account starts with a credit balance"
              checked={creditConfirmed}
              onChange={(event) => setCreditConfirmed(event.target.checked)}
            />
            Yes, that account starts with a credit balance
          </label>
        </p>
      )}
      <button
        type="button"
        className="btn btn-primary"
        disabled={!draft?.ok || busy || (needsCreditConfirm && !creditConfirmed)}
        onClick={onPost}
      >
        Post opening balances
      </button>
    </section>
  );
}

function AddAccountTab({ accounts, onSaved }: { accounts: readonly ChartAccount[]; onSaved: () => Promise<void> }) {
  const [code, setCode] = useState('');
  const [name, setName] = useState('');
  const [type, setType] = useState('asset');
  const [taxLine, setTaxLine] = useState('');
  const [taxLines, setTaxLines] = useState<readonly { id: string; label: string }[]>([]);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');
  const [saved, setSaved] = useState('');
  const holder = accounts.find((account) => account.code === code.trim());
  const needsLine = (type === 'revenue' || type === 'expense') && taxLines.length > 0;

  useEffect(() => {
    api<{ id: string; label: string }[]>('/ledger/tax-lines')
      .then(setTaxLines)
      .catch((failure) => setError(errorText(failure)));
  }, []);

  const save = async () => {
    setSaving(true);
    setError('');
    setSaved('');
    try {
      const added = await api<ChartAccount>('/ledger/accounts', {
        method: 'POST',
        body: { code, name, type, taxLineId: needsLine ? taxLine : '' },
      });
      setCode('');
      setName('');
      setTaxLine('');
      setSaved(`Added ${added.code} ${added.name}.`);
      await onSaved();
    } catch (failure) {
      setError(errorText(failure));
    } finally {
      setSaving(false);
    }
  };

  return (
    <section>
      <h2>Add account</h2>
      <p className="ledger-lede">Codes are unique. Built-in accounts stay. They cannot be deleted.</p>
      <div className="ledger-fields">
        <label className="ledger-field">
          Code
          <input type="text" inputMode="numeric" maxLength={6} value={code} onChange={(e) => setCode(e.target.value)} />
        </label>
        <label className="ledger-field">
          Name
          <input type="text" maxLength={150} value={name} onChange={(e) => setName(e.target.value)} />
        </label>
        <label className="ledger-field">
          Type
          <select value={type} onChange={(e) => setType(e.target.value)}>
            <option value="asset">Asset</option>
            <option value="liability">Liability</option>
            <option value="equity">Equity</option>
            <option value="revenue">Income</option>
            <option value="expense">Expense</option>
          </select>
        </label>
        {needsLine && (
          <label className="ledger-field">
            Tax line
            <select value={taxLine} onChange={(e) => setTaxLine(e.target.value)}>
              <option value="">Pick a tax line</option>
              {taxLines.map((line) => (
                <option key={line.id} value={line.id}>{line.label}</option>
              ))}
            </select>
          </label>
        )}
      </div>
      <div className="ledger-bar">
        <span className="ledger-note">
          {holder ? `Code ${holder.code} is already used by ${holder.name}. Pick another code.` : 'Use 3 to 6 digits for the code.'}
        </span>
        <button
          type="button"
          className="btn btn-primary"
          disabled={saving || Boolean(holder) || code.trim() === '' || name.trim() === '' || (needsLine && taxLine === '')}
          onClick={() => void save()}
        >
          Save account
        </button>
      </div>
      {error && <p role="alert">{error}</p>}
      {saved && <p role="status" className="ledger-note">{saved}</p>}
      <p className="ledger-flag warn">
        Cash on hand, Checking, Opening balance equity, and Retained earnings are built in. They cannot be deleted.
      </p>
    </section>
  );
}
