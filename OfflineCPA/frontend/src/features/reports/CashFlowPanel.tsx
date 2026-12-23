import { useEffect, useMemo, useState } from 'react';

import { ApiError, api } from '../../shared/api';
import { humanizeMaskTokens } from '../../shared/maskTokens';

import './reports.css';

/**
 * TD-082: the cash-flow report panel (indirect method). Standalone: it owns its
 * from/to date range picker and fetches /reports/cash-flow?from=…&to=… itself.
 * The parent wires the route to CashFlowReport.HandleAsync and renders this panel.
 *
 * Every figure comes from the API as a decimal number; positive means money came in.
 * The tie-out banner is driven by the server's tiesOut flag and tieOutError text —
 * a mismatch is shown in red, never hidden. Structure and styling follow
 * ScheduleCMapPanel.tsx (the scm-* and reports-* classes in reports.css).
 */

/** One account's movement, as its effect on cash, from the API. */
interface CashFlowLine {
  code: string;
  name: string;
  section: string;
  amount: number;
}

/** The CashFlowResult record, camelCase as the host serializes it. */
interface CashFlowResult {
  from: string;
  to: string;
  netIncome: number;
  workingCapitalChange: number;
  investingChange: number;
  financingChange: number;
  netChangeInCash: number;
  actualCashChange: number;
  tieOutDifference: number;
  tiesOut: boolean;
  tieOutError: string | null;
  lines: CashFlowLine[];
}

interface CashFlowPanelProps {
  /** Optional error sink, matching the other report panels; the panel also shows errors inline. */
  onError?: (message: string) => void;
}

/** Section names, word-for-word from CashFlowReport.cs, in display order. */
const SECTIONS = ['Operating', 'Working capital', 'Investing', 'Financing', 'Cash'] as const;

const SECTION_LABELS: Record<string, string> = {
  Operating: 'Net income (operating accounts)',
  'Working capital': 'Working capital changes (assets and liabilities, excluding cash)',
  Investing: 'Investing (fixed asset accounts)',
  Financing: 'Financing (loan and equity accounts)',
  Cash: 'Cash accounts (actual movement)',
};

const errorText = (error: unknown) =>
  error instanceof ApiError ? error.message : 'The report could not be built. Nothing was saved. Try again.';

/**
 * BG-246: true when an answer carries every field the panel reads, lines included.
 * Any other answer — an error body, another report's shape, a truncated payload — is
 * shown as one plain sentence instead of reaching the render and throwing.
 */
function isCashFlowResult(data: unknown): data is CashFlowResult {
  if (typeof data !== 'object' || data === null) return false;
  const result = data as Record<string, unknown>;
  const numbers = [
    'netIncome',
    'workingCapitalChange',
    'investingChange',
    'financingChange',
    'netChangeInCash',
    'actualCashChange',
    'tieOutDifference',
  ];
  return (
    typeof result.from === 'string' &&
    typeof result.to === 'string' &&
    typeof result.tiesOut === 'boolean' &&
    numbers.every((field) => typeof result[field] === 'number') &&
    Array.isArray(result.lines) &&
    result.lines.every(
      (line) =>
        typeof line === 'object' &&
        line !== null &&
        typeof (line as Record<string, unknown>).amount === 'number' &&
        typeof (line as Record<string, unknown>).section === 'string',
    )
  );
}

/** Display formatting only; the server owns the math and the tie-out decision. */
const money = (value: number) => value.toFixed(2);

function currentYearRange(): { from: string; to: string } {
  const year = new Date().getFullYear();
  return { from: `${year}-01-01`, to: `${year}-12-31` };
}

export function CashFlowPanel({ onError }: CashFlowPanelProps) {
  const [initial] = useState(currentYearRange);
  const [from, setFrom] = useState(initial.from);
  const [to, setTo] = useState(initial.to);
  const [result, setResult] = useState<CashFlowResult | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');

  const rangeReady = from !== '' && to !== '' && from <= to;

  useEffect(() => {
    if (!rangeReady) {
      setLoading(false);
      setResult(null);
      return;
    }
    let active = true;
    setLoading(true);
    setError('');
    const params = new URLSearchParams({ from, to });
    api<CashFlowResult>(`/reports/cash-flow?${params.toString()}`)
      .then((data) => {
        if (!active) return;
        if (!isCashFlowResult(data)) {
          // BG-246: a wrong-shaped answer is a plain sentence, never a render throw.
          const message = 'The report could not be built. Nothing was saved. Try again.';
          setResult(null);
          setError(message);
          onError?.(message);
          return;
        }
        setResult(data);
        onError?.('');
      })
      .catch((err: unknown) => {
        if (!active) return;
        const message = errorText(err);
        setResult(null);
        setError(message);
        onError?.(message);
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [from, to, rangeReady, onError]);

  // Group the detail lines by section, in the fixed section order.
  const grouped = useMemo(() => {
    const bySection = new Map<string, CashFlowLine[]>();
    for (const line of result?.lines ?? []) {
      const humanized = { ...line, name: humanizeMaskTokens(line.name ?? '') };
      const list = bySection.get(line.section) ?? [];
      list.push(humanized);
      bySection.set(line.section, list);
    }
    return SECTIONS.map((section) => ({ section, lines: bySection.get(section) ?? [] }));
  }, [result]);

  return (
    <div className="scm">
      <div className="scm-head">
        <div>
          <h2>Reports · Cash flow</h2>
          <p className="reports-lede">
            Where the money came from and where it went, built from the posted ledger (indirect method). Net income
            is adjusted by the working-capital, investing and financing accounts; the sections must add up to what
            the cash accounts actually moved, and the tie-out below says so in green or in red.
          </p>
        </div>
      </div>

      <div className="reports-pair">
        <label className="reports-field">
          From
          <input type="date" value={from} onChange={(event) => setFrom(event.target.value)} />
        </label>
        <label className="reports-field">
          To
          <input type="date" value={to} onChange={(event) => setTo(event.target.value)} />
        </label>
      </div>
      {!rangeReady && (
        <p className="reports-note">Pick both dates; the end date must be on or after the start date.</p>
      )}

      {loading && rangeReady && <p className="reports-note">Building the report.</p>}

      {error !== '' && (
        <p role="alert" className="reports-error">
          {error}
        </p>
      )}

      {!loading && result && (
        <>
          {/* The tie-out, prominently: green check when the sections prove the cash
              movement, red warning with the server's error text when they do not. */}
          {result.tiesOut ? (
            <p role="status" className="reports-ok">
              ✓ Tie-out passed: the sections add up to {money(result.netChangeInCash)} and the cash accounts moved{' '}
              {money(result.actualCashChange)} — difference {money(result.tieOutDifference)}.
            </p>
          ) : (
            <p role="alert" className="reports-error">
              ⚠ Tie-out failed. {result.tieOutError ?? `The sections add up to ${money(result.netChangeInCash)} but the cash accounts moved ${money(result.actualCashChange)}.`}
            </p>
          )}

          <div className="scm-stats">
            <div>
              <b>{money(result.netIncome)}</b>
              <span>Net income</span>
            </div>
            <div>
              <b>{money(result.netChangeInCash)}</b>
              <span>Net change in cash (sections)</span>
            </div>
            <div>
              <b>{money(result.actualCashChange)}</b>
              <span>Actual cash movement</span>
            </div>
          </div>

          <div className="scm-panel">
            <div className="scm-panel-head">
              <h3>Summary</h3>
              <span className="reports-note">
                {result.from} to {result.to} · positive is money in
              </span>
            </div>
            <div className="scm-panel-body">
              <div className="scm-table-wrap">
                <table className="scm-table scm-fit">
                  <tbody>
                    <tr>
                      <td>Net income (income minus expenses)</td>
                      <td className="num">{money(result.netIncome)}</td>
                    </tr>
                    <tr>
                      <td>Working capital changes</td>
                      <td className="num">{money(result.workingCapitalChange)}</td>
                    </tr>
                    <tr>
                      <td>Investing (fixed assets)</td>
                      <td className="num">{money(result.investingChange)}</td>
                    </tr>
                    <tr>
                      <td>Financing (loans and equity)</td>
                      <td className="num">{money(result.financingChange)}</td>
                    </tr>
                    <tr className="scm-total">
                      <td>Net change in cash (sections add up to)</td>
                      <td className="num">{money(result.netChangeInCash)}</td>
                    </tr>
                    <tr>
                      <td>Actual change in the cash accounts</td>
                      <td className="num">{money(result.actualCashChange)}</td>
                    </tr>
                    <tr className={result.tiesOut ? 'scm-ok' : 'scm-bad'}>
                      <td>Tie-out difference</td>
                      <td className="num">{money(result.tieOutDifference)}</td>
                    </tr>
                  </tbody>
                </table>
              </div>
            </div>
          </div>

          <div className="scm-panel">
            <div className="scm-panel-head">
              <h3>Detail by account</h3>
              <span className="reports-note">each account's effect on cash</span>
            </div>
            <div className="scm-panel-body">
              {result.lines.length === 0 ? (
                <p className="reports-empty">No posted ledger lines in this range.</p>
              ) : (
                <div className="scm-table-wrap">
                  <table className="scm-table scm-fit">
                    <thead>
                      <tr>
                        <th scope="col">Account</th>
                        <th scope="col">Account name</th>
                        <th scope="col" className="num">
                          Effect on cash
                        </th>
                      </tr>
                    </thead>
                    <tbody>
                      {grouped.map(({ section, lines }) => (
                        <SectionRows key={section} section={section} lines={lines} />
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
              <p className="reports-note">
                Cash accounts are the ones the chart seeds as bank accounts; when a chart leaves the kind unset, an
                account counts as cash when its code starts with 10 or its name says cash, bank, checking or savings.
              </p>
            </div>
          </div>
        </>
      )}

      <div className="scm-actionbar">
        <p className="reports-note">Recordkeeping support only, not tax advice.</p>
      </div>
    </div>
  );
}

/** One section's header row, its account rows (or a dimmed no-movement row) and its subtotal. */
function SectionRows({ section, lines }: { section: string; lines: CashFlowLine[] }) {
  const subtotal = lines.reduce((total, line) => total + line.amount, 0);
  return (
    <>
      <tr className="scm-sec">
        <td colSpan={3}>{SECTION_LABELS[section] ?? section}</td>
      </tr>
      {lines.length === 0 ? (
        <tr className="scm-empty">
          <td colSpan={2}>No movement in this range</td>
          <td className="num">—</td>
        </tr>
      ) : (
        lines.map((line, index) => (
          <tr key={`${line.code}-${index}`}>
            <td className="mono">{line.code}</td>
            <td>{line.name}</td>
            <td className="num">{money(line.amount)}</td>
          </tr>
        ))
      )}
      <tr className="scm-sub">
        <td colSpan={2}>Subtotal</td>
        <td className="num">{money(subtotal)}</td>
      </tr>
    </>
  );
}
