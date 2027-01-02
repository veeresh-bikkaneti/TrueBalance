import { useCallback, useEffect, useMemo, useState } from 'react';
import { ApiError, api } from '../../shared/api';
import { isUnimportedPaper } from '../../shared/inboxRule';
import { humanizeMaskTokens } from '../../shared/maskTokens';
import { ExportResult, openContainingFolder } from '../../shared/exportResult';
import { ScheduleCMapPanel } from './ScheduleCMapPanel';
import { CashFlowPanel } from './CashFlowPanel';
import './reports.css';

type Tab = 'reports' | 'close' | 'audit';
type RangeId = 'year' | 'month' | 'quarter' | 'custom';
type Basis = 'cash' | 'accrual';

const TABS: { id: Tab; label: string }[] = [
  { id: 'reports', label: 'Reports' },
  { id: 'close', label: 'Close the year' },
  { id: 'audit', label: 'Audit log' },
];

const RANGES: { id: RangeId; label: string }[] = [
  { id: 'year', label: 'Year' },
  { id: 'month', label: 'Month' },
  { id: 'quarter', label: 'Quarter' },
  { id: 'custom', label: 'Custom dates' },
];

const REPORTS: { id: string; label: string }[] = [
  { id: 'profit-and-loss', label: 'Profit and loss' },
  { id: 'balance-sheet', label: 'Balance sheet' },
  { id: 'trial-balance', label: 'Trial balance' },
  { id: 'general-ledger', label: 'General ledger' },
  { id: 'schedule-c-map', label: 'Schedule C map' },
  { id: 'cash-flow', label: 'Cash flow' },
];

const MONTHS = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
const MONTH_SHORT = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

const ACTION_LABEL: Record<string, string> = {
  DraftCreated: 'Draft',
  Posted: 'Post',
  Reversed: 'Reverse',
  PeriodLocked: 'Lock',
  PeriodReopened: 'Reopen',
  NetworkGateDenied: 'Network denied',
  NetworkGateGranted: 'Network granted',
  VendorPaymentLinked: 'Vendor payment linked',
  VendorPaymentUnlinked: 'Vendor payment unlinked',
  VendorPaymentChanged: 'Vendor payment changed',
  BackupMade: 'Backup made',
  BackupRestored: 'Backup restored',
  BackupOpenFailed: 'Backup open failed',
  ExpenseCreated: 'Expense added',
  ExpenseChanged: 'Expense changed',
  ExpensePosted: 'Expense posted',
  BookEntryLinked: 'Entry linked',
  BookEntryUnlinked: 'Entry unlinked',
  TripCreated: 'Trip added',
  TripChanged: 'Trip changed',
  TaxAnswersSaved: 'Tax answers saved',
  AccountKindSet: 'Account kind set',
  PostRefused: 'Post refused',
  ReportExported: 'Export',
};

const ACTION_FILTERS = ['All', 'Post', 'Reverse', 'Lock', 'Export'];

interface BooksSettings {
  current: { taxYear: number; accountingBasis?: string } | null;
}

interface ReportData {
  name: string;
  title: string;
  periodLabel: string;
  columns: string[];
  rows: string[][];
}

interface ReportResult {
  report: ReportData;
  warnings: string[];
}

interface PeriodRow {
  id: string;
  name: string;
  startDate: string;
  endDate: string;
  isLocked: boolean;
  lockedAtUtc?: string | null;
}

interface CloseResult {
  year: number;
  periodsLocked: number;
  unpostedStagedRows: number;
}

interface InboxPaper {
  id: string;
  fileName: string;
  status: string;
  ready?: string;
  leftOutOnPurpose?: boolean;
  leftOutReason?: string | null;
}

interface AuditRow {
  occurredAtUtc: string;
  action: string;
  details: string;
}

const errorText = (error: unknown) =>
  error instanceof ApiError ? error.message : 'The report could not be built. Nothing was saved. Try again.';

function monthIndex(name: string): number | null {
  const lower = name.toLowerCase();
  const full = MONTHS.findIndex((month) => month.toLowerCase() === lower);
  if (full >= 0) return full + 1;
  const short = MONTH_SHORT.findIndex((month) => month.toLowerCase() === lower);
  return short >= 0 ? short + 1 : null;
}

/** Jan 3 in the tax year. Dec 31, 2025 when the year is different. */
function formatBookDate(year: number, month: number, day: number, taxYear: number): string {
  const text = `${MONTH_SHORT[month - 1]} ${day}`;
  return year === taxYear ? text : `${text}, ${year}`;
}

function parseBookDate(text: string, taxYear: number): string | null {
  const trimmed = text.trim();
  const withYear = /^([A-Za-z]+)\s+(\d{1,2}),\s*(\d{4})$/.exec(trimmed);
  const bare = /^([A-Za-z]+)\s+(\d{1,2})$/.exec(trimmed);
  const match = withYear ?? bare;
  if (!match) return null;
  const month = monthIndex(match[1]);
  if (!month) return null;
  const day = Number(match[2]);
  const year = withYear ? Number(withYear[3]) : taxYear;
  const last = new Date(year, month, 0).getDate();
  if (day < 1 || day > last) return null;
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${year}-${pad(month)}-${pad(day)}`;
}

function dateParts(iso: string): { year: number; month: number; day: number } | null {
  const match = /^(\d{4})-(\d{2})-(\d{2})/.exec(iso);
  if (!match) return null;
  return { year: Number(match[1]), month: Number(match[2]), day: Number(match[3]) };
}

/** The date a stored moment falls on in this PC's own time zone. */
function localDateParts(utc: string): { year: number; month: number; day: number } | null {
  const at = new Date(utc);
  if (Number.isNaN(at.getTime())) return null;
  return { year: at.getFullYear(), month: at.getMonth() + 1, day: at.getDate() };
}

function actionLabel(action: string): string {
  return ACTION_LABEL[action] ?? action;
}

function isMoneyColumn(name: string): boolean {
  return /amount|debit|credit|opening|balance/i.test(name);
}

function isTotal(row: string[]): boolean {
  return row.some((cell) => cell.startsWith('Net income') || cell.startsWith('Total') || cell.includes('liabilities and equity'));
}

function netIncome(report: ReportData): string | null {
  const row = report.rows.find((cells) => cells.includes('Net income'));
  return row ? row[row.length - 1] : null;
}

/**
 * BG-246: true when an answer carries the generic report shape. The cash-flow endpoint
 * answers the same URL pattern with a different shape, so an answer is checked here,
 * once, instead of letting a wrong shape reach the render and throw.
 */
function isReportResult(data: unknown): data is ReportResult {
  const report = (data as ReportResult | null | undefined)?.report;
  return report != null && Array.isArray(report.columns) && Array.isArray(report.rows);
}

function covers(period: PeriodRow, year: number, month: number): boolean {
  const day = `${year}-${String(month).padStart(2, '0')}-01`;
  return period.startDate <= day && day <= period.endDate;
}

function monthStatus(periods: PeriodRow[], year: number, month: number): 'Open' | 'Locked' | 'Not started' {
  const hit = periods.find((period) => covers(period, year, month));
  if (!hit) return 'Not started';
  return hit.isLocked ? 'Locked' : 'Open';
}

function inYear(period: PeriodRow, year: number): boolean {
  return MONTHS.some((_, index) => covers(period, year, index + 1));
}

/**
 * F4: the last locked period, the one the picker opens on and the hint names. One helper, so the
 * control and its phrase can never point at different months.
 */
function lastLocked(locked: PeriodRow[]): PeriodRow | null {
  return locked[locked.length - 1] ?? null;
}

/** The latest lock date among the periods, written like "Mar 15, 2026". Empty when none is recorded. */
function lastLockDate(locked: PeriodRow[]): string {
  const latest = locked.map((period) => period.lockedAtUtc ?? '').sort().pop();
  return latest ? new Date(latest).toLocaleDateString('en-US', { month: 'short', day: 'numeric', year: 'numeric' }) : '';
}

/** Every locked period inside the displayed year, oldest first; any of them can be reopened. */
function lockedInYear(periods: PeriodRow[], year: number): PeriodRow[] {
  return periods
    .filter((period) => period.isLocked && inYear(period, year))
    .sort((a, b) => a.startDate.localeCompare(b.startDate));
}

/** Reports, year close, and the read-only audit log. */
export function ReportsScreen() {
  const [tab, setTab] = useState<Tab>('reports');
  const [year, setYear] = useState<number | null>(null);
  const [basis, setBasis] = useState<Basis>('cash');
  const [error, setError] = useState('');

  useEffect(() => {
    let active = true;
    api<BooksSettings>('/books/settings')
      .then((data) => {
        if (!active) return;
        setYear(data.current?.taxYear ?? new Date().getFullYear());
        if (data.current?.accountingBasis === 'accrual') setBasis('accrual');
      })
      .catch((err: unknown) => {
        if (!active) return;
        setYear(new Date().getFullYear());
        setError(errorText(err));
      });
    return () => {
      active = false;
    };
  }, []);

  return (
    <div className="reports">
      <div className="reports-tabs" role="tablist" aria-label="Reports">
        {TABS.map((item) => (
          <button
            key={item.id}
            type="button"
            role="tab"
            id={`reports-tab-${item.id}`}
            aria-selected={tab === item.id}
            aria-controls={`reports-panel-${item.id}`}
            className={tab === item.id ? 'reports-tab active' : 'reports-tab'}
            onClick={() => {
              setTab(item.id);
              setError('');
            }}
          >
            {item.label}
          </button>
        ))}
      </div>
      {error && (
        <p role="alert" className="reports-error">
          {error}
        </p>
      )}
      {tab === 'reports' && year !== null && (
        <ReportsTab year={year} basis={basis} onError={setError} />
      )}
      {tab === 'close' && year !== null && <CloseTab year={year} onError={setError} />}
      {tab === 'audit' && year !== null && <AuditTab year={year} onError={setError} />}
    </div>
  );
}

function ReportsTab({ year, basis, onError }: { year: number; basis: Basis; onError: (message: string) => void }) {
  const [range, setRange] = useState<RangeId>('year');
  const [month, setMonth] = useState(1);
  const [quarter, setQuarter] = useState(1);
  const [fromText, setFromText] = useState('Jan 1');
  const [toText, setToText] = useState('Jan 31');
  const [kind, setKind] = useState(REPORTS[0].id);
  const [report, setReport] = useState<ReportResult | null>(null);
  const [loading, setLoading] = useState(true);
  const [packetBusy, setPacketBusy] = useState(false);
  const [saved, setSaved] = useState<ExportResult | null>(null);

  const fromIso = range === 'custom' ? parseBookDate(fromText, year) : null;
  const toIso = range === 'custom' ? parseBookDate(toText, year) : null;
  const rangeReady = range !== 'custom' || (fromIso !== null && toIso !== null && fromIso <= toIso);

  const query = (() => {
    const params = new URLSearchParams({ year: String(year) });
    if (range === 'month') params.set('month', String(month));
    if (range === 'quarter') params.set('quarter', String(quarter));
    if (range === 'custom' && fromIso && toIso) {
      params.delete('year');
      params.set('from', fromIso);
      params.set('to', toIso);
    }
    return params.toString();
  })();

  useEffect(() => {
    if (kind === 'schedule-c-map' || kind === 'cash-flow') {
      // Both panels build their own screen from their own request and answer shape; the
      // generic table path below stays untouched for the other reports. BG-246: fetching
      // cash-flow here stored the CashFlowResult answer as `report`, and the render read
      // report.report.rows off undefined and threw, taking the whole screen down.
      setReport(null);
      setLoading(false);
      return;
    }
    if (!rangeReady) return;
    let active = true;
    setLoading(true);
    api<ReportResult>(`/reports/${kind}?${query}&format=json`)
      .then((data) => {
        if (!active) return;
        if (!isReportResult(data)) {
          // BG-246: a wrong-shaped answer is a plain sentence, never a render throw.
          setReport(null);
          onError('The report could not be built. Nothing was saved. Try again.');
          return;
        }
        setReport(data);
        onError('');
      })
      .catch((err: unknown) => {
        if (!active) return;
        setReport(null);
        onError(errorText(err));
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [kind, query, rangeReady, onError]);

  // BG-149: the backend writes the export file to disk itself and answers with the
  // path it saved to; there is no blob to download in the page any more.
  const download = async (format: 'csv' | 'xlsx') => {
    setSaved(null);
    try {
      const result = await api<ExportResult>(`/reports/${kind}?${query}&format=${format}`);
      onError('');
      setSaved(result);
    } catch (err) {
      onError(errorText(err));
    }
  };

  // BG-139: the button used to give no feedback at all, so a click looked like a no-op.
  const packet = async () => {
    setPacketBusy(true);
    setSaved(null);
    try {
      const result = await api<ExportResult>('/exports/cpa-packet', { method: 'POST', body: { taxYear: year } });
      onError('');
      setSaved(result);
    } catch (err) {
      onError(errorText(err));
    } finally {
      setPacketBusy(false);
    }
  };

  const income = report ? netIncome(report.report) : null;

  return (
    <div id="reports-panel-reports" role="tabpanel" aria-labelledby="reports-tab-reports" className="reports">
      <div>
        <h2>Reports</h2>
        <p className="reports-lede">The figures are the posted account balances. A fiscal-year start comes later.</p>
      </div>
      <div className="reports-switch" role="group" aria-label="Date range">
        {RANGES.map((item) => (
          <button
            key={item.id}
            type="button"
            aria-current={range === item.id ? 'page' : 'false'}
            onClick={() => setRange(item.id)}
          >
            {item.label}
          </button>
        ))}
      </div>
      {range === 'month' && (
        <label className="reports-field">
          Month
          <select aria-label="Month" value={month} onChange={(event) => setMonth(Number(event.target.value))}>
            {MONTHS.map((name, index) => (
              <option key={name} value={index + 1}>{name}</option>
            ))}
          </select>
        </label>
      )}
      {range === 'quarter' && (
        <label className="reports-field">
          Quarter
          <select aria-label="Quarter" value={quarter} onChange={(event) => setQuarter(Number(event.target.value))}>
            {[1, 2, 3, 4].map((q) => (
              <option key={q} value={q}>Q{q}</option>
            ))}
          </select>
        </label>
      )}
      {range === 'custom' && (
        <div className="reports-pair">
          <label className="reports-field">
            From
            <input value={fromText} autoComplete="off" placeholder="Jan 1" onChange={(event) => setFromText(event.target.value)} />
          </label>
          <label className="reports-field">
            To
            <input value={toText} autoComplete="off" placeholder="Jan 31" onChange={(event) => setToText(event.target.value)} />
          </label>
        </div>
      )}
      {range === 'custom' && !rangeReady && (
        <p className="reports-note">Use Jan 3 inside this year, or Dec 31, 2025 outside it.</p>
      )}
      {kind !== 'schedule-c-map' && (
        <>
          <div className="reports-actions">
            {kind !== 'cash-flow' && (
              <>
                {/* BG-246: the cash-flow URL is the dedicated endpoint's, which answers
                    JSON and ignores format, so the generic file downloads do not apply. */}
                <button type="button" className="btn btn-quiet" disabled={!rangeReady} onClick={() => void download('csv')}>Download CSV</button>
                <button type="button" className="btn btn-quiet" disabled={!rangeReady} onClick={() => void download('xlsx')}>Download XLSX</button>
              </>
            )}
            <button type="button" className="btn btn-primary" disabled={packetBusy} onClick={() => void packet()}>{packetBusy ? 'Building…' : 'Build CPA packet'}</button>
          </div>
          {saved && (
            <p className="reports-note" role="status">
              Saved to {saved.savedTo}{' '}
              <button type="button" className="btn btn-quiet" onClick={() => openContainingFolder(saved.savedTo)}>
                Open folder
              </button>
            </p>
          )}
          <p className="reports-lede">Recordkeeping basis: {basis}. Build CPA packet saves a zip.</p>
        </>
      )}
      <div className="reports-switch" role="group" aria-label="Report">
        {REPORTS.map((item) => (
          <button
            key={item.id}
            type="button"
            aria-current={kind === item.id ? 'page' : 'false'}
            onClick={() => setKind(item.id)}
          >
            {item.label}
          </button>
        ))}
      </div>
      {kind === 'schedule-c-map' ? (
        <ScheduleCMapPanel query={query} rangeReady={rangeReady} onError={onError} />
      ) : kind === 'cash-flow' ? (
        <CashFlowPanel onError={onError} />
      ) : (
        <>
          {report && <p className="reports-note">{report.report.periodLabel}</p>}
          {income && (
            <div className="reports-hero">
              <span>Net income</span>
              <strong>{income}</strong>
            </div>
          )}
          {report?.warnings.map((warning) => (
            <p key={warning} className="reports-warn">{humanizeMaskTokens(warning)}</p>
          ))}
          {loading && <p className="reports-note">Building the report.</p>}
          {!loading && report && report.report.rows.length === 0 && (
            <p className="reports-empty">No rows in this range.</p>
          )}
          {!loading && report && report.report.rows.length > 0 && (
            <div className="reports-table-wrap">
              <table className="reports-table">
                <thead>
                  <tr>
                    {report.report.columns.map((column, index) => (
                      <th key={`${column}-${index}`} className={isMoneyColumn(column) ? 'num' : undefined}>{column}</th>
                    ))}
                  </tr>
                </thead>
                <tbody>
                  {report.report.rows.map((row, rowIndex) => (
                    <tr key={rowIndex} className={isTotal(row) ? 'total' : undefined}>
                      {report.report.columns.map((column, index) => (
                        <td key={`${column}-${index}`} className={isMoneyColumn(column) ? 'num' : undefined}>{row[index] ?? ''}</td>
                      ))}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </>
      )}
    </div>
  );
}

function CloseTab({ year, onError }: { year: number; onError: (message: string) => void }) {
  const [periods, setPeriods] = useState<PeriodRow[]>([]);
  const [papers, setPapers] = useState<InboxPaper[]>([]);
  const [reasons, setReasons] = useState<Record<string, string>>({});
  const [loaded, setLoaded] = useState(false);
  const [note, setNote] = useState('');
  const [typed, setTyped] = useState('');
  const [yearTyped, setYearTyped] = useState('');
  // TD-103: the change history records why.
  const [reopenReason, setReopenReason] = useState('');
  const [yearReason, setYearReason] = useState('');
  const [targetId, setTargetId] = useState<string | null>(null);
  const [confirmClose, setConfirmClose] = useState(false);
  const [busy, setBusy] = useState(false);
  // BG-240: the tab works on the selected year, not only the books' tax year, so a
  // prior year can be locked from the screen. The selector below lists every year
  // the periods know about plus the tax year and defaults to the tax year.
  const [selectedYear, setSelectedYear] = useState(year);
  // TD-104: asked for when the confirm step opens. A warning only; a failed read shows the error.
  const [unreconciled, setUnreconciled] = useState<readonly { code: string; name: string }[]>([]);
  useEffect(() => {
    setUnreconciled([]);
    if (!confirmClose) return;
    let active = true;
    api<{ code: string; name: string }[]>(`/reconcile/unreconciled?through=${selectedYear}-12-31`)
      .then((list) => {
        if (active && Array.isArray(list)) setUnreconciled(list);
      })
      .catch((err: unknown) => {
        if (active) onError(errorText(err));
      });
    return () => {
      active = false;
    };
  }, [confirmClose, selectedYear, onError]);

  const refresh = useCallback(() => {
    Promise.all([
      api<PeriodRow[]>('/ledger/periods'),
      api<InboxPaper[]>('/papers').catch(() => [] as InboxPaper[]),
    ])
      .then(([rows, inboxRows]) => {
        setPeriods(rows);
        setPapers(Array.isArray(inboxRows) ? inboxRows : []);
        onError('');
      })
      .catch((err: unknown) => onError(errorText(err)))
      .finally(() => setLoaded(true));
  }, [onError]);

  useEffect(() => {
    refresh();
  }, [refresh]);

  // Every year a period touches, plus the tax year (which may have no periods yet).
  const years = useMemo(() => {
    const found = new Set<number>([year]);
    for (const period of periods) {
      const start = dateParts(period.startDate);
      const end = dateParts(period.endDate);
      if (start) found.add(start.year);
      if (end) found.add(end.year);
    }
    return [...found].sort((a, b) => a - b);
  }, [periods, year]);

  // BG-173 + BG-179 (decision 8): Close the year reads the same one inbox rule as
  // Home and the inbox chips (shared/inboxRule, mirroring the backend InboxRule.IsUnimported).
  const unimportedPapers = papers.filter(isUnimportedPaper);
  // Left-out papers stay on the list so they can be put back before the year locks.
  const leaveOutPapers = papers.filter((paper) => isUnimportedPaper(paper) || paper.leftOutOnPurpose === true);
  const locked = lockedInYear(periods, selectedYear);
  // The picked period, defaulting to the latest locked one until the owner chooses another, so the
  // picker and the phrase it asks for name the same month (F4).
  const reopenTarget = locked.find((period) => period.id === targetId) ?? lastLocked(locked);
  const phrase = reopenTarget ? `UNLOCK ${reopenTarget.name}` : '';
  // The typed phrase is a safety rule: it must equal the expected phrase exactly, not contain it.
  const reopenReady = reopenTarget !== null && typed === phrase && reopenReason.trim() !== '';
  // BG-163: with all 12 months locked there is nothing left to lock.
  const yearLocked = MONTHS.every((_, index) => monthStatus(periods, selectedYear, index + 1) === 'Locked');
  const lockedOn = lastLockDate(locked);
  const yearPhrase = `UNLOCK ${selectedYear}`;
  const yearReopenReady = yearTyped === yearPhrase && yearReason.trim() !== '';

  // BG-253: a tick writes the leave-out. An empty reason does not count, and Lock stays
  // off until the server says every unimported paper is left out.
  const leaveOut = async (paper: InboxPaper, next: boolean) => {
    const reason = (reasons[paper.id] ?? '').trim();
    if (next && !reason) {
      onError('Give a short reason for leaving this paper out.');
      return;
    }
    setBusy(true);
    try {
      await api(`/papers/${paper.id}/left-out`, {
        method: 'POST',
        body: { leftOut: next, reason: next ? reason : undefined },
      });
      onError('');
      refresh();
    } catch (err) {
      onError(errorText(err));
    } finally {
      setBusy(false);
    }
  };

  const lock = async () => {
    if (unimportedPapers.length > 0) return;
    setBusy(true);
    try {
      const result = await api<CloseResult>(`/ledger/years/${selectedYear}/close`, {
        method: 'POST',
        body: { allowUnimportedPapers: false },
      });
      setConfirmClose(false);
      setNote(`Locked ${result.periodsLocked} periods. ${result.unpostedStagedRows} rows are still waiting. They stay unposted.`);
      setTyped('');
      onError('');
      refresh();
    } catch (err) {
      onError(errorText(err));
    } finally {
      setBusy(false);
    }
  };

  const reopen = async () => {
    if (!reopenTarget || !reopenReady) return;
    setBusy(true);
    try {
      await api(`/ledger/periods/${reopenTarget.id}/reopen`, { method: 'POST', body: { confirmation: typed, reason: reopenReason.trim() } });
      setNote(`${reopenTarget.name} is open again.`);
      setReopenReason('');
      setTyped('');
      onError('');
      refresh();
    } catch (err) {
      onError(errorText(err));
    } finally {
      setBusy(false);
    }
  };

  const reopenYear = async () => {
    if (!yearReopenReady) return;
    setBusy(true);
    try {
      const result = await api<{ reopened: number }>(`/ledger/years/${selectedYear}/reopen`, {
        method: 'POST',
        body: { phrase: yearTyped, reason: yearReason.trim() },
      });
      setNote(`Reopened ${result.reopened} periods of ${selectedYear}. They accept new posts again.`);
      setYearTyped('');
      setYearReason('');
      onError('');
      refresh();
    } catch (err) {
      onError(errorText(err));
    } finally {
      setBusy(false);
    }
  };

  return (
    <div id="reports-panel-close" role="tabpanel" aria-labelledby="reports-tab-close" className="reports">
      <div>
        <h2>Close the year</h2>
        <p className="reports-lede">Calendar year {selectedYear}. You can lock with rows still waiting. They stay unposted. After the lock, post into a locked month is refused.</p>
      </div>
      <label className="reports-field">
        Year
        <select
          aria-label="Year"
          value={selectedYear}
          onChange={(event) => {
            setSelectedYear(Number(event.target.value));
            // The typed phrases and the confirm step belong to the year they named.
            setTyped('');
            setYearTyped('');
            setReopenReason('');
            setYearReason('');
            setTargetId(null);
            setConfirmClose(false);
            setNote('');
          }}
        >
          {years.map((option) => (
            <option key={option} value={option}>
              {option}
            </option>
          ))}
        </select>
      </label>
      <ul className="reports-months">
        {MONTHS.map((name, index) => {
          const status = monthStatus(periods, selectedYear, index + 1);
          const tone = status === 'Open' ? 'open' : status === 'Not started' ? 'later' : '';
          return (
            <li key={name} className={tone}>
              <span>{name}</span>
              <span>{status}</span>
            </li>
          );
        })}
      </ul>
      {note && <p className="reports-ok">{note}</p>}
      {loaded && periods.length === 0 && <p className="reports-note">No periods are in these books yet.</p>}
      {leaveOutPapers.length > 0 && (
        <div className="reports-warn reports-block" role="region" aria-label="Unimported papers in inbox">
          {unimportedPapers.length > 0 && (
            <p>
              <strong>Unimported papers in your inbox ({unimportedPapers.length}):</strong> Add each paper in{' '}
              <a href="#/papers">Paper inbox</a> or leave it out on purpose, with a reason, before locking {selectedYear}.
            </p>
          )}
          <ul className="reports-unimported">
            {leaveOutPapers.map((paper) => (
              <li key={paper.id}>
                <label>
                  <input
                    type="checkbox"
                    checked={paper.leftOutOnPurpose === true}
                    onChange={(event) => {
                      void leaveOut(paper, event.target.checked);
                    }}
                  />{' '}
                  Leave out on purpose: <span className="mono">{paper.fileName}</span> ({paper.status})
                </label>
                {paper.leftOutOnPurpose !== true && (
                  <label className="reports-field">
                    Reason
                    <input
                      aria-label={`Reason for leaving out ${paper.fileName}`}
                      value={reasons[paper.id] ?? ''}
                      onChange={(event) =>
                        setReasons((current) => ({ ...current, [paper.id]: event.target.value }))
                      }
                    />
                  </label>
                )}
              </li>
            ))}
          </ul>
        </div>
      )}
      {confirmClose ? (
        <div className="reports-block">
          <p>This locks all 12 months of {selectedYear}. Locked months refuse new posts.</p>
          {unreconciled.length > 0 && (
            <p className="reports-warn" role="alert">
              Not reconciled through the end of {selectedYear}: {unreconciled.map((a) => `${a.code} ${a.name}`).join(', ')}.{' '}
              <a href="#/reconcile">Reconcile first</a>, or confirm to lock anyway.
            </p>
          )}
          <p>
            <button type="button" className="btn btn-primary" disabled={busy || unimportedPapers.length > 0} onClick={() => void lock()}>
              Confirm
            </button>
            <button type="button" className="btn btn-quiet" disabled={busy} onClick={() => setConfirmClose(false)}>
              Cancel
            </button>
          </p>
        </div>
      ) : (
        <p>
          <button
            type="button"
            className="btn btn-primary"
            disabled={busy || yearLocked || unimportedPapers.length > 0}
            onClick={() => setConfirmClose(true)}
          >
            {yearLocked ? `${selectedYear} is locked` : `Lock calendar year ${selectedYear}`}
          </button>
          {yearLocked && lockedOn && <span className="reports-note"> Locked on {lockedOn}.</span>}
        </p>
      )}
      {reopenTarget && (
        <div className="reports-block">
          <h3>Reopen a locked period</h3>
          <label className="reports-field">
            Period to reopen
            <select
              aria-label="Period to reopen"
              // F4: keyed on the period, so the control always renders showing the month its phrase names.
              key={reopenTarget.id}
              value={reopenTarget.id}
              onChange={(event) => {
                setTargetId(event.target.value);
                setTyped('');
                setReopenReason('');
              }}
            >
              {locked.map((period) => (
                <option key={period.id} value={period.id}>
                  {period.name}
                </option>
              ))}
            </select>
          </label>
          <p className="reports-lede">Reopen asks the owner to type UNLOCK plus the period name. For this period that is {phrase}.</p>
          <label className="reports-field">
            Type {phrase}
            <input value={typed} autoComplete="off" placeholder={phrase} onChange={(event) => setTyped(event.target.value)} />
          </label>
          <label className="reports-field">
            Why reopen this period?
            <input value={reopenReason} maxLength={200} onChange={(event) => setReopenReason(event.target.value)} />
          </label>
          <p>
            <button type="button" className="btn btn-primary" disabled={!reopenReady || busy} onClick={() => void reopen()}>
              Reopen
            </button>
          </p>
        </div>
      )}
      {locked.length > 0 && (
        <div className="reports-block">
          <h3>Reopen the whole year</h3>
          <p className="reports-lede">One phrase reopens every locked period of {selectedYear}. Type {yearPhrase} to confirm.</p>
          <label className="reports-field">
            Type {yearPhrase}
            <input
              value={yearTyped}
              autoComplete="off"
              placeholder={yearPhrase}
              onChange={(event) => setYearTyped(event.target.value)}
            />
          </label>
          <label className="reports-field">
            Why reopen the year?
            <input value={yearReason} maxLength={200} onChange={(event) => setYearReason(event.target.value)} />
          </label>
          <p>
            <button type="button" className="btn btn-primary" disabled={!yearReopenReady || busy} onClick={() => void reopenYear()}>
              Reopen the whole year
            </button>
          </p>
        </div>
      )}
    </div>
  );
}

function AuditTab({ year, onError }: { year: number; onError: (message: string) => void }) {
  const [rows, setRows] = useState<AuditRow[]>([]);
  const [when, setWhen] = useState<'all' | 'month'>('all');
  const [month, setMonth] = useState(1);
  const [action, setAction] = useState('All');

  useEffect(() => {
    let active = true;
    api<AuditRow[]>('/ledger/audit')
      .then((data) => {
        if (active) {
          setRows(data);
          onError('');
        }
      })
      .catch((err: unknown) => {
        if (active) onError(errorText(err));
      });
    return () => {
      active = false;
    };
  }, [onError]);

  const shown = rows.filter((row) => {
    if (action !== 'All' && actionLabel(row.action) !== action) return false;
    if (when === 'all') return true;
    const parts = localDateParts(row.occurredAtUtc);
    return parts !== null && parts.year === year && parts.month === month;
  });

  return (
    <div id="reports-panel-audit" role="tabpanel" aria-labelledby="reports-tab-audit" className="reports">
      <div>
        <h2>Audit log</h2>
        <p className="reports-lede">Read only. You can filter by date and action. You cannot edit or delete a row. Details are masked.</p>
      </div>
      <div className="reports-filters">
        <fieldset>
          <legend>Date</legend>
          <label><input type="radio" name="when" checked={when === 'all'} onChange={() => setWhen('all')} /> All of {year}</label>
          <label>
            <input type="radio" name="when" checked={when === 'month'} onChange={() => setWhen('month')} /> {MONTHS[month - 1]} {year}
          </label>
          <label className="reports-field">
            Month
            <select aria-label="Audit month" value={month} onChange={(event) => { setMonth(Number(event.target.value)); setWhen('month'); }}>
              {MONTHS.map((name, index) => (
                <option key={name} value={index + 1}>{name}</option>
              ))}
            </select>
          </label>
        </fieldset>
        <fieldset>
          <legend>Action</legend>
          {ACTION_FILTERS.map((name) => (
            <label key={name}>
              <input type="radio" name="act" checked={action === name} onChange={() => setAction(name)} /> {name}
            </label>
          ))}
        </fieldset>
      </div>
      <div className="reports-table-wrap">
        <table className="reports-table">
          <thead>
            <tr>
              <th>Date</th>
              <th>Action</th>
              <th>Masked details</th>
            </tr>
          </thead>
          <tbody>
            {shown.map((row, index) => {
              const parts = localDateParts(row.occurredAtUtc);
              const date = parts ? formatBookDate(parts.year, parts.month, parts.day, year) : row.occurredAtUtc;
              return (
                <tr key={`${row.occurredAtUtc}-${index}`}>
                  <td>{date}</td>
                  <td>{actionLabel(row.action)}</td>
                  <td>{row.details}</td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      {shown.length === 0 && <p className="reports-empty">No audit rows for this filter.</p>}
    </div>
  );
}
