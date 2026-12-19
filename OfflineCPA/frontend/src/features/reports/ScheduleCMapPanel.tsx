import { Fragment, useCallback, useEffect, useMemo, useState } from 'react';
import type { ReactNode } from 'react';

import { ApiError, api, apiFile } from '../../shared/api';

import './reports.css';

/** The payload every /api/reports/* JSON answer shares. */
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

interface ScheduleCMapPanelProps {
  /** The range query ReportsTab builds (year plus month, quarter or from/to). */
  query: string;
  /** False while a custom range is half-typed; nothing is fetched then. */
  rangeReady: boolean;
  onError: (message: string) => void;
}

const READY_TEXT = 'Ready for your CPA';
const NOT_READY_TEXT = 'Not ready for your CPA';
const NOT_LOCKED_SENTENCE = 'Numbers can still change until you lock the year';
const COMPUTED_LINES = new Set(['SCHC-7', 'SCHC-28', 'SCHC-29']);
const LEDGER_PATH = '/ledger';
const DRILL_REGION_ID = 'scm-drill-region';
const DRILL_CLOSE_ID = 'scm-drill-close';

const errorText = (error: unknown) =>
  error instanceof ApiError ? error.message : 'The report could not be built. Nothing was saved. Try again.';

/** The same save path ReportsTab uses for its downloads. */
function saveBlob(blob: Blob, filename: string) {
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = filename;
  link.click();
  URL.revokeObjectURL(url);
}

function isMoneyColumn(name: string): boolean {
  return /amount|debit|credit|opening|balance/i.test(name);
}

interface Fact {
  field: string;
  value: string;
}

interface TodoRow {
  code: string;
  name: string;
  status: string;
  amount: string;
}

interface ExcludedRow {
  code: string;
  name: string;
  label: string;
  amount: string;
}

interface TieStep {
  step: string;
  amount: string;
}

interface TieCause {
  code: string;
  name: string;
  amount: string;
}

interface MapModel {
  facts: Fact[];
  lockValue: string;
  readiness: string | null;
  todos: TodoRow[];
  excluded: ExcludedRow[];
  transfersNote: string | null;
  tieSteps: TieStep[];
  tieCauses: TieCause[];
  difference: string | null;
  line29: string | null;
  worksheet: { cells: string[]; index: number }[];
}

/**
 * Sorts the flat API rows into the panels the mockup shows. Cell positions follow the
 * backend contract: 0 Account, 1 Account name, 2 Tax line, 3 Line label, 4 Recorded,
 * 5 Deductible, 6 Section.
 */
function parseModel(rows: string[][]): MapModel {
  const model: MapModel = {
    facts: [],
    lockValue: '',
    readiness: null,
    todos: [],
    excluded: [],
    transfersNote: null,
    tieSteps: [],
    tieCauses: [],
    difference: null,
    line29: null,
    worksheet: [],
  };
  rows.forEach((cells, index) => {
    const section = cells[6] ?? '';
    if (section === 'Header') {
      model.facts.push({ field: cells[1] ?? '', value: cells[3] ?? '' });
    } else if (section === 'Status') {
      model.readiness = cells[1] ?? null;
    } else if (section === 'To do') {
      model.todos.push({
        code: cells[0] ?? '',
        name: cells[1] ?? '',
        status: cells[3] ?? '',
        amount: cells[4] ?? '',
      });
    } else if (section === 'Excluded on purpose') {
      if ((cells[0] ?? '') === '' && (cells[3] ?? '') === '' && (cells[4] ?? '') === '') {
        // The transfers note row carries only its text.
        model.transfersNote = cells[1] ?? null;
      } else {
        model.excluded.push({
          code: cells[0] ?? '',
          name: cells[1] ?? '',
          label: cells[3] ?? '',
          amount: cells[4] ?? '',
        });
      }
    } else if (section === 'Tie-out') {
      if ((cells[0] ?? '') !== '') {
        // A non-zero difference names the accounts causing it.
        model.tieCauses.push({ code: cells[0] ?? '', name: cells[1] ?? '', amount: cells[4] ?? '' });
      } else {
        const step = cells[3] ?? '';
        model.tieSteps.push({ step, amount: cells[4] ?? '' });
        if (step === 'Difference') model.difference = cells[4] ?? null;
      }
    } else if (section === 'Note' || section === 'Part I' || section === 'Part II' || section === 'Part V') {
      model.worksheet.push({ cells, index });
      if ((cells[2] ?? '') === 'SCHC-29') model.line29 = cells[4] ?? null;
    }
  });
  model.lockValue = model.facts.find((fact) => fact.field === 'Lock status')?.value ?? '';
  return model;
}

interface DrillState {
  /** DOM id of the trigger button, so focus can return to it when the region closes. */
  domId: string;
  kind: 'line' | 'account';
  id: string;
  label: string;
}

/**
 * A worksheet row trigger. It is a real button, so Tab reaches it and browsers fire the
 * click on Enter and Space; Enter is also handled on keydown (with preventDefault, so a
 * real browser still opens exactly once) because jsdom sends no click from a key press.
 */
function DrillTrigger({
  id,
  expanded,
  className,
  onOpen,
  children,
}: {
  id: string;
  expanded: boolean;
  className: string;
  onOpen: () => void;
  children: ReactNode;
}) {
  return (
    <button
      type="button"
      id={id}
      className={className}
      aria-expanded={expanded}
      aria-controls={expanded ? DRILL_REGION_ID : undefined}
      onClick={onOpen}
      onKeyDown={(event) => {
        if (event.key === 'Enter') {
          event.preventDefault();
          onOpen();
        }
      }}
    >
      {children}
    </button>
  );
}

/**
 * The Schedule C map screen (BG-136): the year's books laid out on the form, in form order,
 * built from the schedule-c-map report rows. Every name, amount and note comes from the API,
 * already masked server-side; nothing here hardcodes a business or account name.
 */
export function ScheduleCMapPanel({ query, rangeReady, onError }: ScheduleCMapPanelProps) {
  const [result, setResult] = useState<ReportResult | null>(null);
  const [loading, setLoading] = useState(true);
  const [drill, setDrill] = useState<DrillState | null>(null);
  const [drillData, setDrillData] = useState<ReportData | null>(null);
  const [drillLoading, setDrillLoading] = useState(false);
  const [drillError, setDrillError] = useState('');
  const [csvBusy, setCsvBusy] = useState(false);
  const [csvNote, setCsvNote] = useState('');

  useEffect(() => {
    if (!rangeReady) {
      setLoading(false);
      setResult(null);
      return;
    }
    let active = true;
    setLoading(true);
    // A new range rebuilds the rows, so any open drill-down no longer has its trigger row.
    setDrill(null);
    setDrillData(null);
    setDrillError('');
    api<ReportResult>(`/reports/schedule-c-map?${query}&format=json`)
      .then((data) => {
        if (!active) return;
        setResult(data);
        onError('');
      })
      .catch((error: unknown) => {
        if (!active) return;
        setResult(null);
        onError(errorText(error));
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [query, rangeReady, onError]);

  const closeDrill = useCallback((domId: string) => {
    setDrill(null);
    setDrillData(null);
    setDrillError('');
    setDrillLoading(false);
    // The trigger row is always rendered, so focus can go back to it right away.
    document.getElementById(domId)?.focus();
  }, []);

  // Escape closes the drill-down from anywhere, and stops the shell's Escape-to-go-back
  // from also firing while the region is open.
  useEffect(() => {
    if (!drill) return;
    const onKey = (event: KeyboardEvent) => {
      if (event.key !== 'Escape') return;
      event.stopPropagation();
      closeDrill(drill.domId);
    };
    window.addEventListener('keydown', onKey, true);
    return () => window.removeEventListener('keydown', onKey, true);
  }, [drill, closeDrill]);

  // Focus moves into the region when it opens.
  useEffect(() => {
    if (drill) document.getElementById(DRILL_CLOSE_ID)?.focus();
  }, [drill]);

  useEffect(() => {
    if (!drill || !rangeReady) return;
    let active = true;
    setDrillLoading(true);
    setDrillError('');
    const params = new URLSearchParams(query);
    params.set(drill.kind, drill.id);
    api<ReportData>(`/reports/schedule-c-map/drill-down?${params.toString()}`)
      .then((data) => {
        if (!active) return;
        setDrillData(data);
        setDrillLoading(false);
      })
      .catch((error: unknown) => {
        if (!active) return;
        setDrillError(errorText(error));
        setDrillLoading(false);
      });
    return () => {
      active = false;
    };
  }, [drill, query, rangeReady]);

  const toggleDrill = (next: DrillState) => {
    if (drill?.domId === next.domId) {
      closeDrill(next.domId);
      return;
    }
    setDrillData(null);
    setDrillError('');
    setDrill(next);
  };

  const downloadCsv = async () => {
    setCsvBusy(true);
    setCsvNote('');
    try {
      const blob = await apiFile(`/reports/schedule-c-map?${query}&format=csv`);
      saveBlob(blob, 'schedule-c-map.csv');
      onError('');
      setCsvNote('schedule-c-map.csv saved. If no save dialog appeared, look in your Downloads folder.');
    } catch (error) {
      onError(errorText(error));
    } finally {
      setCsvBusy(false);
    }
  };

  const assignLine = () => {
    // The ledger screen keeps its tab in local state, so the hash reaches the screen rather
    // than the Add account tab itself; the tax-line picker lives on that tab.
    window.location.hash = LEDGER_PATH;
  };

  const model = useMemo(() => parseModel(result?.report.rows ?? []), [result]);
  const basis = model.facts.find((fact) => fact.field === 'Basis')?.value ?? '';
  const differenceIsZero = model.difference !== null && Number.parseFloat(model.difference) === 0;
  const sumAmounts = (amounts: string[]) =>
    amounts.reduce((total, amount) => total + (Number.parseFloat(amount) || 0), 0).toFixed(2);
  const todoTotal = sumAmounts(model.todos.map((todo) => todo.amount));
  const excludedTotal = sumAmounts(model.excluded.map((item) => item.amount));

  /** The read-only drill-down region, rendered as a worksheet row right under its trigger. */
  const drillRow = (labelledBy: string): ReactNode => (
    <tr key={`drill-${labelledBy}`} className="scm-drillrow">
      <td colSpan={5}>
        <div className="scm-drill" role="region" id={DRILL_REGION_ID} aria-labelledby={labelledBy}>
          <div className="scm-drill-head">
            <p className="scm-drill-title">{drillData?.title ?? drill?.label ?? ''}</p>
            <button
              type="button"
              id={DRILL_CLOSE_ID}
              className="btn btn-quiet scm-btn-sm"
              onClick={() => drill && closeDrill(drill.domId)}
            >
              Close
            </button>
          </div>
          {drillLoading && <p className="reports-note">Loading the transactions.</p>}
          {drillError !== '' && (
            <p role="alert" className="reports-error">
              {drillError}
            </p>
          )}
          {drillData && (
            <div className="scm-drill-scroll">
              <p className="reports-note">{drillData.periodLabel}</p>
              <table className="scm-drill-table">
                <thead>
                  <tr>
                    {drillData.columns.map((column, columnIndex) => (
                      <th key={columnIndex} scope="col" className={isMoneyColumn(column) ? 'num' : undefined}>
                        {column}
                      </th>
                    ))}
                  </tr>
                </thead>
                <tbody>
                  {drillData.rows.map((cells, rowIndex) => (
                    <tr key={rowIndex}>
                      {drillData.columns.map((column, columnIndex) => (
                        <td key={columnIndex} className={isMoneyColumn(column) ? 'num' : undefined}>
                          {cells[columnIndex] ?? ''}
                        </td>
                      ))}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
      </td>
    </tr>
  );

  // The worksheet, in API row order: section header rows when the Part changes, a line label
  // row when the tax line changes, account rows indented under their line, bold subtotals,
  // dimmed empty lines with an em dash, highlighted computed lines, and small note rows.
  const worksheetRows: ReactNode[] = [];
  {
    let section = '';
    let line = '';
    for (const { cells, index } of model.worksheet) {
      const rowSection = cells[6] ?? '';
      if (rowSection === 'Note') {
        worksheetRows.push(
          <tr key={`note-${index}`} className="scm-note">
            <td colSpan={5}>{cells[1] ?? ''}</td>
          </tr>,
        );
        continue;
      }
      if (rowSection !== section) {
        section = rowSection;
        line = '';
        worksheetRows.push(
          <tr key={`section-${index}`} className="scm-sec">
            <td colSpan={5}>{rowSection}</td>
          </tr>,
        );
      }
      const code = cells[0] ?? '';
      const name = cells[1] ?? '';
      const lineId = cells[2] ?? '';
      const label = cells[3] ?? '';
      const isComputed = COMPUTED_LINES.has(lineId);
      const isSubtotal = name === 'Subtotal';
      const isPartVTotal = rowSection === 'Part V' && code === '' && name !== '' && !isSubtotal;
      const isEmptyLine =
        code === '' && name === '' && lineId !== '' && (cells[4] ?? '') === '' && (cells[5] ?? '') === '';

      if (isComputed) {
        line = lineId;
        worksheetRows.push(
          <tr key={index} className="scm-calc">
            <td colSpan={3}>{label}</td>
            <td className="num">{cells[4] ?? ''}</td>
            <td className="num">{cells[5] ?? ''}</td>
          </tr>,
        );
        continue;
      }
      if (isEmptyLine) {
        line = lineId;
        worksheetRows.push(
          <tr key={index} className="scm-empty">
            <td colSpan={3}>{label}</td>
            <td className="num">—</td>
            <td className="num">—</td>
          </tr>,
        );
        continue;
      }
      if (lineId !== '' && lineId !== line) {
        line = lineId;
        const domId = `scm-trigger-line-${index}`;
        const expanded = drill?.domId === domId;
        worksheetRows.push(
          <tr key={`line-${index}`} className="scm-ln">
            <td colSpan={5}>
              <DrillTrigger
                id={domId}
                expanded={expanded}
                className="scm-lnbtn"
                onOpen={() => toggleDrill({ domId, kind: 'line', id: lineId, label })}
              >
                {label}
              </DrillTrigger>
            </td>
          </tr>,
        );
        if (expanded) worksheetRows.push(drillRow(domId));
      }
      if (isSubtotal) {
        worksheetRows.push(
          <tr key={index} className="scm-sub">
            <td colSpan={3}>{label !== '' ? `${label} · ${name}` : name}</td>
            <td className="num">{cells[4] ?? ''}</td>
            <td className="num">{cells[5] ?? ''}</td>
          </tr>,
        );
      } else if (isPartVTotal) {
        worksheetRows.push(
          <tr key={index} className="scm-total">
            <td colSpan={3}>{name}</td>
            <td className="num">{cells[4] ?? ''}</td>
            <td className="num">{cells[5] ?? ''}</td>
          </tr>,
        );
      } else if (code !== '') {
        const domId = `scm-trigger-account-${index}`;
        const expanded = drill?.domId === domId;
        worksheetRows.push(
          <tr key={index}>
            <td />
            <td className="mono">{code}</td>
            <td className="scm-ind">
              <DrillTrigger
                id={domId}
                expanded={expanded}
                className="scm-rowbtn"
                onOpen={() => toggleDrill({ domId, kind: 'account', id: code, label: name })}
              >
                {name}
              </DrillTrigger>
            </td>
            <td className="num">{cells[4] ?? ''}</td>
            <td className="num">{cells[5] ?? ''}</td>
          </tr>,
        );
        if (expanded) worksheetRows.push(drillRow(domId));
      }
    }
  }

  return (
    <div className="scm">
      <div className="scm-head">
        <div>
          <h2>Reports · Schedule C map</h2>
          <p className="reports-lede">
            The year's books laid out on the Schedule C form, in form order. Every line with activity carries a
            subtotal; accounts sit under their line. Nothing is guessed — an account with no line is a to-do at the
            top, not a silent drop.
          </p>
        </div>
        {model.readiness !== null && (
          <span
            className={
              model.readiness === READY_TEXT
                ? 'scm-pill ok'
                : model.readiness === NOT_READY_TEXT
                  ? 'scm-pill warn'
                  : 'scm-pill info'
            }
          >
            {model.readiness}
          </span>
        )}
      </div>

      {model.lockValue === NOT_LOCKED_SENTENCE && (
        <div className="scm-banner" role="status">
          <span>
            <b>This year is not locked.</b> {model.lockValue}
          </span>
        </div>
      )}

      {result?.warnings.map((warning) => (
        <p key={warning} className="reports-warn">
          {warning}
        </p>
      ))}

      {loading && <p className="reports-note">Building the report.</p>}

      {!loading && result && result.report.rows.length === 0 && (
        <p className="reports-empty">No rows in this range.</p>
      )}

      {!loading && result && result.report.rows.length > 0 && (
        <>
          <div className="scm-stats">
            <div>
              <b>{model.line29 ?? '—'}</b>
              <span>Line 29 · tentative profit</span>
            </div>
            <div>
              <b>{todoTotal}</b>
              <span>
                Not on a tax line yet ({model.todos.length} {model.todos.length === 1 ? 'account' : 'accounts'})
              </span>
            </div>
            <div>
              <b>{excludedTotal}</b>
              <span>
                Left out on purpose ({model.excluded.length} {model.excluded.length === 1 ? 'item' : 'items'})
              </span>
            </div>
          </div>

          <div className="scm-panel">
            <div className="scm-panel-head">
              <h3>Report header</h3>
              {basis !== '' && <span className="scm-pill info">{basis}</span>}
            </div>
            <div className="scm-panel-body">
              <dl className="scm-kv">
                {model.facts.map((fact) => (
                  <Fragment key={fact.field}>
                    <dt>{fact.field}</dt>
                    <dd className={fact.field === 'Tax year' ? 'mono' : undefined}>{fact.value}</dd>
                  </Fragment>
                ))}
              </dl>
            </div>
          </div>

          <div className="scm-panel">
            <div className="scm-panel-head">
              <h3>To do before your CPA</h3>
              {model.todos.length > 0 && (
                <span className="scm-pill warn">
                  {model.todos.length} {model.todos.length === 1 ? 'account needs' : 'accounts need'} a line
                </span>
              )}
            </div>
            <div className="scm-panel-body">
              {model.todos.length === 0 ? (
                <p className="reports-note">Every account with activity is on a tax line.</p>
              ) : (
                <div className="scm-table-wrap">
                  <table className="scm-table scm-fit">
                    <thead>
                      <tr>
                        <th scope="col">Account</th>
                        <th scope="col">Account name</th>
                        <th scope="col">Status</th>
                        <th scope="col" className="num">
                          Recorded
                        </th>
                        <th scope="col">
                          <span className="vh">Action</span>
                        </th>
                      </tr>
                    </thead>
                    <tbody>
                      {model.todos.map((todo) => (
                        <tr key={todo.code}>
                          <td className="mono">{todo.code}</td>
                          <td>{todo.name}</td>
                          <td>
                            <span className="scm-pill warn">{todo.status}</span>
                          </td>
                          <td className="num">{todo.amount}</td>
                          <td className="scm-actioncell">
                            <button
                              type="button"
                              className="btn btn-quiet scm-btn-sm"
                              aria-label={`Assign a line — ${todo.name} (${todo.code})`}
                              onClick={assignLine}
                            >
                              Assign a line
                            </button>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
              <p className="reports-note">
                "Assign a line" opens the existing account mapping on the ledger screen — no new mapping screen. The
                report shows <b>Not ready for your CPA</b> until none are left, and <b>Ready for your CPA</b> after.
              </p>
            </div>
          </div>

          <div className="scm-panel">
            <div className="scm-panel-head">
              <h3>Left out on purpose</h3>
              <span className="reports-note">with amounts, so nothing disappears silently</span>
            </div>
            <div className="scm-panel-body">
              {model.excluded.length > 0 && (
                <div className="scm-table-wrap">
                  <table className="scm-table scm-fit">
                    <thead>
                      <tr>
                        <th scope="col">Account</th>
                        <th scope="col">Account name</th>
                        <th scope="col">Why it is left out</th>
                        <th scope="col" className="num">
                          Amount
                        </th>
                      </tr>
                    </thead>
                    <tbody>
                      {model.excluded.map((item) => (
                        <tr key={item.code}>
                          <td className="mono">{item.code}</td>
                          <td>{item.name}</td>
                          <td>{item.label}</td>
                          <td className="num">{item.amount}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
              {model.transfersNote !== null && <p className="reports-note">{model.transfersNote}</p>}
            </div>
          </div>

          {worksheetRows.length > 0 && (
            <div className="scm-table-wrap">
              <table className="scm-table">
                <caption>{result.report.periodLabel}</caption>
                <thead>
                  <tr>
                    <th scope="col">Schedule C line</th>
                    <th scope="col">Account</th>
                    <th scope="col">Account name</th>
                    <th scope="col" className="num">
                      Recorded
                    </th>
                    <th scope="col" className="num">
                      Deductible
                    </th>
                  </tr>
                </thead>
                <tbody>{worksheetRows}</tbody>
              </table>
            </div>
          )}

          {model.tieSteps.length > 0 && (
            <div className="scm-panel">
              <div className="scm-panel-head">
                <h3>Tie-out — the books prove line 29</h3>
                {model.difference !== null && (
                  <span className={differenceIsZero ? 'scm-pill ok' : 'scm-pill bad'}>
                    Difference {model.difference}
                  </span>
                )}
              </div>
              <div className="scm-panel-body">
                <div className="scm-table-wrap">
                  <table className="scm-table scm-fit">
                    <thead>
                      <tr>
                        <th scope="col">Step</th>
                        <th scope="col" className="num">
                          Amount
                        </th>
                      </tr>
                    </thead>
                    <tbody>
                      {model.tieSteps.map((step, stepIndex) => {
                        const isDifference = step.step === 'Difference';
                        const rowClass = isDifference
                          ? differenceIsZero
                            ? 'scm-ok'
                            : 'scm-bad'
                          : step.step.startsWith('Line 29')
                            ? 'scm-total'
                            : undefined;
                        return (
                          <tr key={stepIndex} className={rowClass}>
                            <td>{step.step}</td>
                            <td className="num">{step.amount}</td>
                          </tr>
                        );
                      })}
                      {model.tieCauses.map((cause, causeIndex) => (
                        <tr key={`cause-${causeIndex}`} className="scm-bad">
                          <td>
                            <span className="mono">{cause.code}</span> {cause.name}
                          </td>
                          <td className="num">{cause.amount}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
                <p className="reports-note">
                  Each step shows its amount. If the difference is not 0.00 it shows in red with the accounts causing
                  it.
                </p>
              </div>
            </div>
          )}
        </>
      )}

      <div className="scm-actionbar">
        <p className="reports-note">Recordkeeping support only, not tax advice.</p>
        <span className="scm-grow" />
        <button
          type="button"
          className="btn btn-primary"
          disabled={!rangeReady || csvBusy}
          onClick={() => void downloadCsv()}
        >
          Download CSV
        </button>
      </div>
      {csvNote !== '' && (
        <p role="status" className="reports-note">
          {csvNote}
        </p>
      )}
    </div>
  );
}
