import { Fragment, useCallback, useEffect, useMemo, useState } from 'react';
import type { ReactNode } from 'react';

import { ApiError, api } from '../../shared/api';
import { humanizeMaskTokens } from '../../shared/maskTokens';
import { ExportResult, openContainingFolder } from '../../shared/exportResult';

import './reports.css';
import { ContractLabor } from './ContractLabor';
import { CostOfGoodsPartThree } from './CostOfGoodsPartThree';
import { VehiclePartFour } from './VehiclePartFour';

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
/** BG-194 (decision 12): the fixed-asset purchases row, as the backend labels it, and the approved sentence when none were found. */
const FIXED_ASSET_PURCHASES_LABEL = 'Equipment and other asset purchases - goes to depreciation, preparer to handle';
const NO_FIXED_ASSET_PURCHASES_WORDING =
  'No fixed-asset purchases found (items expensed directly, like small equipment, stay on their expense line)';
const COMPUTED_LINES = new Set(['SCHC-3', 'SCHC-5', 'SCHC-7', 'SCHC-28', 'SCHC-29']);
const LEDGER_PATH = '/ledger';
const DRILL_REGION_ID = 'scm-drill-region';
const DRILL_CLOSE_ID = 'scm-drill-close';

const errorText = (error: unknown) =>
  error instanceof ApiError ? error.message : 'The report could not be built. Nothing was saved. Try again.';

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
  /**
   * Accounts listed directly under this step (the not-on-Schedule-C take-out listings).
   * They render in normal styling — they are not difference causes.
   */
  listings?: TieCause[];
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
  headline: string | null;
  warningRows: string[];
  todos: TodoRow[];
  excluded: ExcludedRow[];
  transfersNote: string | null;
  tieSentence: string | null;
  tieSteps: TieStep[];
  tieCauses: TieCause[];
  difference: string | null;
  line29: string | null;
  recordsFooter: string | null;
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
    headline: null,
    warningRows: [],
    todos: [],
    excluded: [],
    transfersNote: null,
    tieSentence: null,
    tieSteps: [],
    tieCauses: [],
    difference: null,
    line29: null,
    recordsFooter: null,
    worksheet: [],
  };
  rows.forEach((rawCells, index) => {
    // BG-180: composed text reads raw PII mask tokens ([ADDR fp:...]) as artifacts, so
    // every cell is humanized once here, in the one place the rows are parsed. Raw
    // record views (the drill-down table) do not come through here and keep their tokens.
    const cells = rawCells.map((cell) => humanizeMaskTokens(cell ?? ''));
    const section = cells[6] ?? '';
    // Label text sits in cell 3 per the row contract; cell 1 is the fallback so a row
    // shaped the old way (text in the name cell) still renders instead of disappearing.
    const labelText = (cells[3] ?? '') !== '' ? cells[3] : (cells[1] ?? '');
    if (section === 'Header') {
      model.facts.push({ field: cells[1] ?? '', value: cells[3] ?? '' });
    } else if (section === 'Status') {
      model.readiness = cells[1] ?? null;
    } else if (section === 'Headline') {
      model.headline = labelText;
    } else if (section === 'Warning') {
      model.warningRows.push(labelText);
    } else if (section === 'Final Note') {
      model.recordsFooter = labelText;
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
        // BG-194 (decision 12): when no fixed-asset purchases were found, the row says
        // the approved sentence instead of the raw label plus "none found".
        const noneFound = (cells[4] ?? '') === 'none found';
        const fixedAssetPurchases = (cells[3] ?? '') === FIXED_ASSET_PURCHASES_LABEL;
        model.excluded.push({
          code: cells[0] ?? '',
          name: cells[1] ?? '',
          label: noneFound && fixedAssetPurchases ? NO_FIXED_ASSET_PURCHASES_WORDING : (cells[3] ?? ''),
          amount: noneFound && fixedAssetPurchases ? '' : (cells[4] ?? ''),
        });
      }
    } else if (section === 'Tie-out') {
      if ((cells[0] ?? '') !== '') {
        const account = { code: cells[0] ?? '', name: cells[1] ?? '', amount: cells[4] ?? '' };
        if ((cells[2] ?? '') === 'SCHC-NONE') {
          // A not-on-Schedule-C listing: it belongs to the step directly above it (the
          // take-out step) and renders in normal styling, never as a red difference cause.
          const step = model.tieSteps[model.tieSteps.length - 1];
          if (step) (step.listings ??= []).push(account);
          else model.tieCauses.push(account);
        } else {
          // A non-zero difference names the accounts causing it.
          model.tieCauses.push(account);
        }
      } else if ((cells[4] ?? '') === '' && model.tieSentence === null) {
        // The first amount-less tie-out row is the plain sentence that tops the box.
        model.tieSentence = labelText;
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
  /**
   * True for a to-do row trigger: the drill-down opens first, and closing it continues
   * to the existing mapping flow (the ledger screen hash route) instead of stopping here.
   */
  continueToMapping?: boolean;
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

const SCH_C = 'https://www.irs.gov/instructions/i1040sc';
const CPA_CHECKS = [
  {
    text: "Your own health insurance isn't a line 14 or 15 expense. It may go on Schedule 1, line 17.",
    href: SCH_C,
    source: 'Sch C instr. [Moderate 1/1]',
  },
  {
    text: 'Sales tax imposed on the buyer that you pass on: split it to 2260 Sales Tax Payable, so it is not in sales. Sales tax imposed on you as the seller: it stays in sales on line 1, and you deduct what you pay on line 23. A share of sales tax you are allowed to keep is income (Schedule C line 6). Ask your CPA how your state\'s tax works.',
    href: SCH_C,
    source: 'Sch C instr. line 23 [Moderate 1/1]',
  },
  {
    text: 'Business gifts count up to $25 per person a year.',
    href: 'https://www.irs.gov/publications/p463',
    source: 'Pub 463 [Moderate 1/1]',
  },
  {
    text: 'Paid for something that lasts more than 12 months? Only part may count this year.',
    href: SCH_C,
    source: 'Sch C instr. [Moderate 1/1]',
  },
];

/**
 * The Schedule C map screen (BG-136): the year's books laid out on the form, in form order,
 * built from the schedule-c-map report rows. Every name, amount and note comes from the API,
 * already masked server-side; nothing here hardcodes a business or account name.
 */
export function ScheduleCMapPanel({ query, rangeReady, onError }: ScheduleCMapPanelProps) {
  const [result, setResult] = useState<ReportResult | null>(null);
  const [loading, setLoading] = useState(true);
  // Saving Part III moves line 4, so the map is read again.
  const [savedParts, setSavedParts] = useState(0);
  const [drill, setDrill] = useState<DrillState | null>(null);
  const [drillData, setDrillData] = useState<ReportData | null>(null);
  const [drillLoading, setDrillLoading] = useState(false);
  const [drillError, setDrillError] = useState('');
  const [csvBusy, setCsvBusy] = useState(false);
  const [savedCsv, setSavedCsv] = useState<ExportResult | null>(null);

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
  }, [query, rangeReady, onError, savedParts]);

  const closeDrill = useCallback((current: DrillState) => {
    setDrill(null);
    setDrillData(null);
    setDrillError('');
    setDrillLoading(false);
    // The trigger row is always rendered, so focus can go back to it right away.
    document.getElementById(current.domId)?.focus();
    if (current.continueToMapping) {
      // A to-do row shows its drill-down first; closing it continues to the existing
      // mapping flow — the ledger screen hash route, where the tax-line picker lives.
      window.location.hash = LEDGER_PATH;
    }
  }, []);

  // Escape closes the drill-down from anywhere, and stops the shell's Escape-to-go-back
  // from also firing while the region is open.
  useEffect(() => {
    if (!drill) return;
    const onKey = (event: KeyboardEvent) => {
      if (event.key !== 'Escape') return;
      event.stopPropagation();
      closeDrill(drill);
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
      closeDrill(drill);
      return;
    }
    setDrillData(null);
    setDrillError('');
    setDrill(next);
  };

  const downloadCsv = async () => {
    setCsvBusy(true);
    setSavedCsv(null);
    try {
      const result = await api<ExportResult>(`/reports/schedule-c-map?${query}&format=csv`);
      onError('');
      setSavedCsv(result);
    } catch (error) {
      onError(errorText(error));
    } finally {
      setCsvBusy(false);
    }
  };

  const model = useMemo(() => parseModel(result?.report.rows ?? []), [result]);
  // The basis row's label cell carries the preparer sentence now, so match the field by
  // prefix rather than the old exact "Basis" wording; the value cell is what the pill shows.
  const basis = model.facts.find((fact) => fact.field.startsWith('Basis'))?.value ?? '';
  // BG-180: the response-level warnings bypass parseModel, so they are humanized here.
  const allWarnings = useMemo(() => {
    const seen = new Set<string>();
    const combined: string[] = [];
    for (const raw of [...model.warningRows, ...(result?.warnings ?? [])]) {
      const warning = humanizeMaskTokens(raw);
      if (!seen.has(warning)) {
        seen.add(warning);
        combined.push(warning);
      }
    }
    return combined;
  }, [model.warningRows, result?.warnings]);
  const hasCashUnpaidWarning =
    basis.toLowerCase() === 'cash' &&
    allWarnings.some((warning) => /unpaid|accounts payable|accounts receivable|cash basis/i.test(warning));
  const effectiveReadiness =
    model.readiness === READY_TEXT && hasCashUnpaidWarning
      ? 'Draft'
      : model.readiness === READY_TEXT && model.lockValue === NOT_LOCKED_SENTENCE
        ? NOT_READY_TEXT
        : model.readiness;
  const differenceIsZero = model.difference !== null && Number.parseFloat(model.difference) === 0;
  const sumAmounts = (amounts: string[]) =>
    amounts.reduce((total, amount) => total + (Number.parseFloat(amount) || 0), 0).toFixed(2);
  const todoTotal = sumAmounts(model.todos.map((todo) => todo.amount));
  // Excluded category rows carry an amount or the text "none found"; only rows with a real
  // amount count toward the left-out total and the item count.
  const excludedWithAmounts = model.excluded.filter(
    (item) => item.amount !== '' && !Number.isNaN(Number.parseFloat(item.amount)),
  );
  const excludedTotal = sumAmounts(excludedWithAmounts.map((item) => item.amount));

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
              onClick={() => drill && closeDrill(drill)}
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
        // Note rows render under their line in API row order; the text is cell 3 per the
        // contract, with cell 1 as the fallback for rows shaped the old way.
        const noteText = (cells[3] ?? '') !== '' ? cells[3] : (cells[1] ?? '');
        worksheetRows.push(
          <tr key={`note-${index}`} className="scm-note">
            <td colSpan={5}>{noteText}</td>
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
        // Lines 28 and 29 carry " (not final)" in the label while the year is draft;
        // the backend owns the wording, the panel only adds the muted draft styling.
        const isDraft = label.includes('(not final)');
        worksheetRows.push(
          <tr key={index} className={isDraft ? 'scm-calc scm-draft' : 'scm-calc'}>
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
      } else if (name !== '') {
        // An amount with no account behind it, such as mileage from the trip log: shown, with nothing to open.
        worksheetRows.push(
          <tr key={index}>
            <td />
            <td />
            <td className="scm-ind">{name}</td>
            <td className="num">{cells[4] ?? ''}</td>
            <td className="num">{cells[5] ?? ''}</td>
          </tr>,
        );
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
        {effectiveReadiness !== null && (
          <span
            className={
              effectiveReadiness === READY_TEXT
                ? 'scm-pill ok'
                : effectiveReadiness === NOT_READY_TEXT || effectiveReadiness === 'Draft'
                  ? 'scm-pill warn'
                  : 'scm-pill info'
            }
          >
            {effectiveReadiness}
          </span>
        )}
      </div>

      {model.headline !== null && (
        // Draft headline (text starts with "Draft") renders muted; the ready line 29 renders plain.
        <p className={model.headline.startsWith('Draft') ? 'scm-headline scm-muted' : 'scm-headline'}>
          {model.headline}
        </p>
      )}

      {allWarnings.map((warning) => (
        <p key={warning} className="reports-warn">
          {warning}
        </p>
      ))}

      {model.lockValue === NOT_LOCKED_SENTENCE && (
        <div className="scm-banner" role="status">
          <span>
            <b>This year is not locked.</b> {model.lockValue}
          </span>
        </div>
      )}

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
                Left out on purpose ({excludedWithAmounts.length}{' '}
                {excludedWithAmounts.length === 1 ? 'item' : 'items'})
              </span>
            </div>
          </div>

          <div className="scm-panel">
            <div className="scm-panel-head">
              <h3>Report header</h3>
              {basis !== '' && <span className="scm-pill info scm-wrap">{basis}</span>}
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
                      {model.todos.map((todo) => {
                        // A to-do row opens its own account drill-down first; closing the
                        // drill-down continues to the existing mapping flow (ledger hash route).
                        const domId = `scm-trigger-todo-${todo.code}`;
                        const expanded = drill?.domId === domId;
                        const openTodoDrill = () =>
                          toggleDrill({
                            domId,
                            kind: 'account',
                            id: todo.code,
                            label: todo.name,
                            continueToMapping: true,
                          });
                        return (
                          <Fragment key={todo.code}>
                            <tr>
                              <td className="mono">{todo.code}</td>
                              <td>
                                <DrillTrigger
                                  id={domId}
                                  expanded={expanded}
                                  className="scm-rowbtn"
                                  onOpen={openTodoDrill}
                                >
                                  {todo.name}
                                </DrillTrigger>
                              </td>
                              <td>{todo.status}</td>
                              <td className="num">{todo.amount}</td>
                              <td className="scm-actioncell">
                                <button
                                  type="button"
                                  className="btn btn-quiet scm-btn-sm"
                                  aria-label={`Assign a line — ${todo.name} (${todo.code})`}
                                  onClick={openTodoDrill}
                                >
                                  Assign a line
                                </button>
                              </td>
                            </tr>
                            {expanded && drillRow(domId)}
                          </Fragment>
                        );
                      })}
                    </tbody>
                  </table>
                </div>
              )}
              <p className="reports-note">
                A to-do row opens its drill-down first — see what is in the account — and closing the drill-down
                continues to the existing account mapping on the ledger screen; no new mapping screen. The report
                shows <b>Not ready for your CPA</b> until none are left, and <b>Ready for your CPA</b> after.
              </p>
            </div>
          </div>

          <div className="scm-panel">
            <div className="scm-panel-head">
              <h3>Left out on purpose</h3>
              <span className="reports-note">each with an amount or "none found", so nothing disappears silently</span>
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
                      {model.excluded.map((item, itemIndex) => {
                        const hasAmount = item.amount !== '' && !Number.isNaN(Number.parseFloat(item.amount));
                        if (item.code === '') {
                          // A category row: no account behind it, just the category text and
                          // its amount or the text "none found".
                          return (
                            <tr key={`category-${itemIndex}`}>
                              <td colSpan={3}>{item.label !== '' ? item.label : item.name}</td>
                              <td className={hasAmount ? 'num' : undefined}>{item.amount}</td>
                            </tr>
                          );
                        }
                        return (
                          <tr key={item.code}>
                            <td className="mono">{item.code}</td>
                            <td>{item.name}</td>
                            <td>{item.label}</td>
                            <td className="num">{item.amount}</td>
                          </tr>
                        );
                      })}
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

          {(model.tieSteps.length > 0 || model.tieSentence !== null) && (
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
                {model.tieSentence !== null && <p className="scm-tiesentence">{model.tieSentence}</p>}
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
                          <Fragment key={stepIndex}>
                            <tr className={rowClass}>
                              <td>{step.step}</td>
                              <td className="num">{step.amount}</td>
                            </tr>
                            {step.listings?.map((account, listingIndex) => (
                              <tr key={`listing-${stepIndex}-${listingIndex}`}>
                                <td className="scm-ind">
                                  <span className="mono">{account.code}</span> {account.name}
                                </td>
                                <td className="num">{account.amount}</td>
                              </tr>
                            ))}
                          </Fragment>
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

      <ContractLabor year={Number(new URLSearchParams(query).get('taxYear') ?? new Date().getFullYear())} />
      <CostOfGoodsPartThree
        year={Number(new URLSearchParams(query).get('taxYear') ?? new Date().getFullYear())}
        onSaved={() => setSavedParts((count) => count + 1)}
      />
      <VehiclePartFour year={Number(new URLSearchParams(query).get('taxYear') ?? new Date().getFullYear())} />

      <div role="group" aria-labelledby="scm-check-heading">
        <h3 id="scm-check-heading">Check before your CPA</h3>
        {CPA_CHECKS.map((check) => (
          <div key={check.text} className="reports-note">
            <label style={{ display: 'flex', alignItems: 'center', gap: 8, minHeight: 44 }}>
              <input type="checkbox" /> {check.text}
            </label>
            <a
              href={check.href}
              target="_blank"
              rel="noreferrer"
              style={{ display: 'inline-flex', alignItems: 'center', minHeight: 44, minWidth: 44 }}
            >
              {check.source}
            </a>
          </div>
        ))}
        <p className="reports-note">A reading list. Ticks are not saved and change no totals.</p>
      </div>

      {model.recordsFooter !== null && <p className="reports-note">{model.recordsFooter}</p>}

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
      {savedCsv !== null && (
        <p role="status" className="reports-note">
          Saved to {savedCsv.savedTo}{' '}
          <button type="button" className="btn btn-quiet" onClick={() => openContainingFolder(savedCsv.savedTo)}>
            Open folder
          </button>
        </p>
      )}
    </div>
  );
}
