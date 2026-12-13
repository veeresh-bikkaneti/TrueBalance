import { useEffect, useMemo, useState } from 'react';
import { ApiError, api } from '../../shared/api';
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
  openingEntryIso,
  parseBookDate,
  parseMoney,
  round2,
  type AccountRegister,
  type BalanceRow,
  type ChartAccount,
  type JournalLine,
  type TemplateId,
  typeLabel,
} from './format';
import './ledger.css';

type Tab = 'accounts' | 'register' | 'journal' | 'opening' | 'add';

const TABS: { id: Tab; label: string }[] = [
  { id: 'accounts', label: 'Accounts' },
  { id: 'register', label: 'Register' },
  { id: 'journal', label: 'Journal entry' },
  { id: 'opening', label: 'Opening balances' },
  { id: 'add', label: 'Add account' },
];

const TYPE_ORDER = ['Asset', 'Liability', 'Equity', 'Revenue', 'Expense'];

interface BookSettings {
  current: { kind: string; taxYear: number } | null;
}

interface SearchHit {
  entryId: string;
  date: string;
  reference: string | null;
  memo: string;
}

const errorText = (error: unknown) =>
  error instanceof ApiError ? error.message : 'Something went wrong. Try again.';

/**
 * No route lists book periods. Create still requires a period id, so Post sends an empty id
 * and shows whatever the server answers. Do not invent a period.
 */
const UNKNOWN_PERIOD = '00000000-0000-0000-0000-000000000000';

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
  const [hits, setHits] = useState<SearchHit[] | null>(null);
  const [actionError, setActionError] = useState('');
  const [template, setTemplate] = useState<TemplateId>('blank');
  const [entryDate, setEntryDate] = useState('');
  const [reference, setReference] = useState('');
  const [source, setSource] = useState('');
  const [lines, setLines] = useState<JournalLine[]>(blankLines);
  const [openingAmounts, setOpeningAmounts] = useState<Record<string, string>>({});
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    let active = true;
    Promise.all([
      api<ChartAccount[]>('/ledger/accounts'),
      api<BalanceRow[]>('/ledger/balances'),
      api<BookSettings>('/books/settings').catch(() => null),
    ])
      .then(([nextAccounts, nextBalances, books]) => {
        if (!active) return;
        setAccounts(nextAccounts);
        setBalances(nextBalances);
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
      const amount = round2(debit - credit);
      if (!line.accountId || amount === 0) return [];
      return [{ accountId: line.accountId, amount, memo: line.memo || null }];
    });
    try {
      const created = await api<{ id: string }>('/ledger/entries', {
        method: 'POST',
        body: {
          date: iso,
          memo: source.trim() || 'Journal entry',
          periodId: UNKNOWN_PERIOD,
          lines: bodyLines,
          reference: reference.trim() || null,
        },
      });
      await api(`/ledger/entries/${created.id}/post`, { method: 'POST' });
      setLines(blankLines());
      setTemplate('blank');
      setReference('');
      setSource('');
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
    if (!row) return;
    setBusy(true);
    setActionError('');
    try {
      await api(`/ledger/entries/${reversingId}/reverse`, {
        method: 'POST',
        body: { reversalDate: row.date, memo: reason.trim() },
      });
      setReason('');
      setReversingId(null);
      const fresh = await api<AccountRegister>(`/ledger/accounts/${accountId}/register`);
      setRegister(fresh);
      await reloadBalances();
    } catch (error) {
      setActionError(errorText(error));
    } finally {
      setBusy(false);
    }
  };

  const findEntries = async () => {
    const text = query.trim();
    if (!text) {
      setHits(null);
      return;
    }
    setActionError('');
    const params = new URLSearchParams();
    if (/\d/.test(text) && !text.includes(' ')) params.set('reference', text);
    else params.set('memo', text);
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
      setSource('');
      return;
    }
    setLines(linesFromTemplate(TEMPLATES[id], accounts));
    if (id === 'payroll') setSource('Pay stub, period 01');
    if (id === 'owner') setSource('Owner deposit slip');
    if (id === 'depreciation') setSource('Depreciation schedule');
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
        <AccountsTab
          accounts={accounts}
          balanceById={balanceById}
          showHidden={showHidden}
          onToggle={() => setShowHidden((current) => !current)}
        />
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
          onAccount={setAccountId}
          onReverse={(id) => {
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
          template={template}
          entryDate={entryDate}
          reference={reference}
          source={source}
          lines={lines}
          math={math}
          busy={busy}
          onTemplate={applyTemplate}
          onDate={setEntryDate}
          onReference={setReference}
          onSource={setSource}
          onLines={setLines}
          onPost={() => void postJournal()}
          dateOk={parseBookDate(entryDate, bookYear) !== null}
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
      {phase === 'ready' && tab === 'add' && <AddAccountTab />}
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
  const asset = totals.get('Asset') ?? 0;
  const liability = totals.get('Liability') ?? 0;
  const equity = totals.get('Equity') ?? 0;
  const income = totals.get('Revenue') ?? 0;
  const expense = totals.get('Expense') ?? 0;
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
}: {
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
  const figure = (signed: number) => (selected ? displayBalance(selected.type, signed) : signed);
  const reversed = new Set(
    (register?.rows ?? []).map((row) => row.reversesEntryId).filter((id): id is string => Boolean(id)),
  );
  const endingSigned = register && register.rows.length > 0
    ? register.rows[register.rows.length - 1].balance
    : register?.openingBalance ?? 0;
  const ending = figure(endingSigned);
  const accountSigned = selected ? balanceById.get(selected.accountId) ?? 0 : 0;
  const matches = selected ? round2(displayBalance(selected.type, accountSigned)) === round2(ending) : false;
  const reversing = register?.rows.find((row) => row.entryId === reversingId) ?? null;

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
        <button type="button" className="btn btn-quiet" onClick={onFind}>Find</button>
      </div>
      {register && (
        <p className="ledger-banner">
          <span>Opening balance <b>{money(figure(register.openingBalance))}</b></span>
        </p>
      )}
      {registerError && <p role="alert">{registerError}</p>}
      {!register && !registerError && selected && <p className="ledger-note">Loading the register.</p>}
      {register && (
        <div className="ledger-table-wrap">
          <table className="ledger-table">
            <thead>
              <tr>
                <th>Date</th>
                <th>Reference</th>
                <th>Payee or memo</th>
                <th className="num">Debit</th>
                <th className="num">Credit</th>
                <th className="num">Balance</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {register.rows.map((row) => {
                const target = register.rows.find((item) => item.entryId === row.reversesEntryId);
                return (
                  <tr key={`${row.entryId}-${row.balance}`}>
                    <td>{formatBookDate(row.date, bookYear)}</td>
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
                          Reverse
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
            <span className="ledger-pill warn">Reason required</span>
          </header>
          <div className="ledger-pad">
            <p className="ledger-note">
              The original stays. The new entry links back to it. Type a reason. Reverse stays off until that box has text.
            </p>
            <label className="ledger-field">
              Reason
              <textarea value={reason} onChange={(event) => onReason(event.target.value)} placeholder="Why this entry should be reversed" />
            </label>
            <div className="ledger-bar">
              <span className="ledger-note">Type a reason. Reverse stays off until that box has text.</span>
              <button type="button" className="btn btn-primary" disabled={reason.trim() === '' || busy} onClick={onConfirm}>
                Reverse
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
                  <td>{formatBookDate(hit.date, bookYear)}</td>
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
  template,
  entryDate,
  reference,
  source,
  lines,
  math,
  busy,
  dateOk,
  onTemplate,
  onDate,
  onReference,
  onSource,
  onLines,
  onPost,
}: {
  accounts: ChartAccount[];
  template: TemplateId;
  entryDate: string;
  reference: string;
  source: string;
  lines: JournalLine[];
  math: ReturnType<typeof journalMath>;
  busy: boolean;
  dateOk: boolean;
  onTemplate: (id: TemplateId) => void;
  onDate: (value: string) => void;
  onReference: (value: string) => void;
  onSource: (value: string) => void;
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
          {(['blank', 'payroll', 'owner', 'depreciation'] as const).map((id) => (
            <button
              key={id}
              type="button"
              className="btn btn-quiet btn-sm"
              aria-current={template === id ? 'page' : 'false'}
              onClick={() => onTemplate(id)}
            >
              {id === 'blank' ? 'Blank' : id === 'payroll' ? 'Payroll' : id === 'owner' ? 'Owner contribution' : 'Depreciation'}
            </button>
          ))}
        </div>
      </div>
      <div className="ledger-fields">
        <label className="ledger-field">
          Date
          <input type="text" value={entryDate} onChange={(event) => onDate(event.target.value)} placeholder="Jan 3" />
        </label>
        <label className="ledger-field">
          Reference
          <input type="text" value={reference} onChange={(event) => onReference(event.target.value)} />
        </label>
        <label className="ledger-field">
          Source document
          <input type="text" value={source} onChange={(event) => onSource(event.target.value)} placeholder="None yet" />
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
                  <input type="text" aria-label="Debit" value={line.debit} onChange={(event) => update(line.key, { debit: event.target.value })} />
                </td>
                <td className="num">
                  <input type="text" aria-label="Credit" value={line.credit} onChange={(event) => update(line.key, { credit: event.target.value })} />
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
      {template === 'payroll' && (
        <p className="ledger-callout">TrueBalance records the amounts you enter. It does not compute withholding or file payroll forms.</p>
      )}
      {template === 'owner' && (
        <p className="ledger-note">Template only. The $1,000.00 already in the register is a different posted entry.</p>
      )}
      <div className="ledger-bar">
        <span className="ledger-note">
          {note}{math.difference !== 0 ? '. Post stays off until the difference is $0.00.' : ''}
        </span>
        <button type="button" className="btn btn-primary" disabled={postOff} onClick={onPost}>
          Post
        </button>
      </div>
    </section>
  );
}

function openingEquity(accounts: readonly ChartAccount[], kind: string | null): ChartAccount | null {
  const code = equityCodeFor(kind);
  if (code) return accounts.find((account) => account.code === code) ?? null;
  return accounts.find((account) => account.code === '3000') ?? accounts.find((account) => account.code === '3100') ?? null;
}

function openingDraft(
  accounts: readonly ChartAccount[],
  amounts: Record<string, string>,
  equityId: string,
): { ok: boolean; lines: { accountId: string; amount: number }[]; debits: number; credits: number } {
  const lines: { accountId: string; amount: number }[] = [];
  let sumCents = 0;
  for (const account of accounts) {
    if (account.accountId === equityId) continue;
    if (account.type !== 'Asset' && account.type !== 'Liability') continue;
    const parsed = amounts[account.accountId]?.trim() ? parseMoney(amounts[account.accountId]) : 0;
    if (parsed === null || parsed === 0) continue;
    const signed = account.type === 'Liability' ? -Math.abs(parsed) : Math.abs(parsed);
    sumCents += Math.round(signed * 100);
    lines.push({ accountId: account.accountId, amount: signed });
  }
  const equityAmount = round2(-sumCents / 100);
  if (equityAmount !== 0) lines.push({ accountId: equityId, amount: equityAmount });
  let debitCents = 0;
  let creditCents = 0;
  for (const line of lines) {
    if (line.amount > 0) debitCents += Math.round(line.amount * 100);
    else creditCents += Math.round(-line.amount * 100);
  }
  return {
    ok: lines.length > 1 && debitCents === creditCents && debitCents > 0,
    lines,
    debits: debitCents / 100,
    credits: creditCents / 100,
  };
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
  const start = bookYear ? formatBookDate(`${bookYear}-01-01`, bookYear) : '';
  const entryIso = bookYear ? openingEntryIso(bookYear) : '';
  const entryLabel = entryIso ? formatBookDate(entryIso, bookYear) : '';
  const items = accounts.filter((account) => account.isActive && (account.type === 'Asset' || account.type === 'Liability'));
  const draft = equity ? openingDraft(accounts, amounts, equity.accountId) : null;
  const byId = new Map(accounts.map((account) => [account.accountId, account]));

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
                      value={amounts[account.accountId] ?? ''}
                      onChange={(event) => onAmount(account.accountId, event.target.value)}
                    />
                  </td>
                </tr>
              ))}
              <tr className="total">
                <td>{equity ? `Equity · ${equity.name}` : 'Opening balance equity'}</td>
                <td className="num">{draft ? money(Math.abs(draft.lines.find((line) => line.accountId === equity?.accountId)?.amount ?? 0)) : money(0)}</td>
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
      <button type="button" className="btn btn-primary" disabled={!draft?.ok || busy} onClick={onPost}>
        Post opening balances
      </button>
    </section>
  );
}

function AddAccountTab() {
  return (
    <section>
      <h2>Add account</h2>
      <p className="ledger-lede">Codes are unique. Built-in accounts stay. They cannot be deleted.</p>
      <p className="ledger-note">
        There is no route that adds an account. Built-in accounts stay, so this form stays off.
      </p>
      <div className="ledger-fields">
        <label className="ledger-field">
          Code
          <input type="text" defaultValue="" disabled />
        </label>
        <label className="ledger-field">
          Name
          <input type="text" defaultValue="" disabled />
        </label>
        <label className="ledger-field">
          Type
          <select disabled defaultValue="Asset">
            <option>Asset</option>
            <option>Liability</option>
            <option>Equity</option>
            <option>Income</option>
            <option>Expense</option>
          </select>
        </label>
        <label className="ledger-field">
          Tax line (optional)
          <input type="text" placeholder="Optional tax line" disabled />
        </label>
      </div>
      <div className="ledger-bar">
        <span className="ledger-note">Save stays off until an account can be added.</span>
        <button type="button" className="btn btn-primary" disabled>
          Save account
        </button>
      </div>
      <p className="ledger-flag warn">
        Cash on hand, Checking, Opening balance equity, and Retained earnings are built in. They cannot be deleted.
      </p>
    </section>
  );
}
