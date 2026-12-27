import { useEffect, useMemo, useState } from 'react';

import { ApiError } from '../../shared/api';

import {
  finishReconciliation,
  formatMoney,
  getReconciliationStatus,
  listReconcileAccounts,
  listReconcileLines,
  parseIsoDate,
  parseMoneyInput,
  toCents,
  undoReconciliation,
  type ReconcileAccountRow,
  type ReconcileLine,
  type ReconciliationResult,
} from './api';
import { appDate } from '../../shared/dates';

const errorText = (error: unknown) =>
  error instanceof ApiError ? error.message : 'Something went wrong. Try again.';

/**
 * TD-069: reconcile one account to a bank statement. The owner picks the account, keys the
 * statement's end date and ending balance, and ticks the posted lines the statement shows as
 * cleared. The difference (statement balance minus the cleared sum) updates on every tick, in
 * integer cents so no cent drifts, and Finish stays off until the difference is exactly $0.00.
 * BG-237: when the statement period's newest marker is a finish, an Undo reconciliation button
 * shows; undoing writes the ReconciliationUndone audit row and hides the button again.
 */
export function ReconcileScreen() {
  const [phase, setPhase] = useState<'loading' | 'ready' | 'error'>('loading');
  const [loadError, setLoadError] = useState('');
  const [accounts, setAccounts] = useState<ReconcileAccountRow[]>([]);
  const [accountId, setAccountId] = useState('');
  const [endDate, setEndDate] = useState('');
  const [endingBalance, setEndingBalance] = useState('');
  const [lines, setLines] = useState<ReconcileLine[] | null>(null);
  const [linesError, setLinesError] = useState('');
  const [cleared, setCleared] = useState<ReadonlySet<string>>(new Set());
  const [busy, setBusy] = useState(false);
  const [actionError, setActionError] = useState('');
  const [finished, setFinished] = useState<ReconciliationResult | null>(null);
  const [reconciled, setReconciled] = useState(false);
  const [undone, setUndone] = useState<string | null>(null);

  useEffect(() => {
    let active = true;
    listReconcileAccounts()
      .then((nextAccounts) => {
        if (!active) return;
        setAccounts(nextAccounts);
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

  const isoEndDate = parseIsoDate(endDate);

  useEffect(() => {
    if (!accountId || !isoEndDate) {
      setLines(null);
      setReconciled(false);
      return undefined;
    }
    let active = true;
    setLines(null);
    setLinesError('');
    setCleared(new Set());
    setFinished(null);
    setUndone(null);
    setReconciled(false);
    listReconcileLines(accountId, isoEndDate)
      .then((nextLines) => {
        if (active) setLines(nextLines);
      })
      .catch((error: unknown) => {
        if (active) setLinesError(errorText(error));
      });
    // BG-237: the undo button follows the statement period's newest marker. A failed read
    // fails closed — the button stays hidden rather than offering an undo that will refuse.
    getReconciliationStatus(accountId, isoEndDate)
      .then((status) => {
        if (active) setReconciled(status.reconciled);
      })
      .catch(() => {
        if (active) setReconciled(false);
      });
    return () => {
      active = false;
    };
  }, [accountId, isoEndDate]);

  const selected = accounts.find((account) => account.accountId === accountId) ?? null;
  const statementCents = useMemo(() => {
    const parsed = parseMoneyInput(endingBalance);
    return parsed === null ? null : toCents(parsed);
  }, [endingBalance]);

  const clearedCents = useMemo(
    () => (lines ?? []).reduce((sum, line) => (cleared.has(line.entryId) ? sum + toCents(line.amount) : sum), 0),
    [lines, cleared],
  );
  const differenceCents = statementCents === null ? null : statementCents - clearedCents;
  const canFinish =
    phase === 'ready' &&
    selected !== null &&
    isoEndDate !== null &&
    statementCents !== null &&
    lines !== null &&
    differenceCents === 0 &&
    !busy;

  const toggle = (entryId: string) => {
    setFinished(null);
    setActionError('');
    setCleared((prev) => {
      const next = new Set(prev);
      if (next.has(entryId)) {
        next.delete(entryId);
      } else {
        next.add(entryId);
      }
      return next;
    });
  };

  const onFinish = async () => {
    if (!canFinish || !selected || !isoEndDate || statementCents === null) return;
    setBusy(true);
    setActionError('');
    setFinished(null);
    setUndone(null);
    try {
      const result = await finishReconciliation({
        accountId: selected.accountId,
        statementEndDate: isoEndDate,
        statementEndingBalance: statementCents / 100,
        clearedEntryIds: (lines ?? []).filter((line) => cleared.has(line.entryId)).map((line) => line.entryId),
      });
      setFinished(result);
      setReconciled(true);
    } catch (error) {
      setActionError(errorText(error));
    } finally {
      setBusy(false);
    }
  };

  // BG-237: undo is offered exactly when the statement period's newest marker is a finish.
  const canUndo = phase === 'ready' && selected !== null && isoEndDate !== null && reconciled && !busy;

  const onUndo = async () => {
    if (!canUndo || !selected || !isoEndDate) return;
    setBusy(true);
    setActionError('');
    setFinished(null);
    setUndone(null);
    try {
      const result = await undoReconciliation(selected.accountId, isoEndDate);
      setReconciled(false);
      setUndone(result.statementEndDate);
    } catch (error) {
      setActionError(errorText(error));
    } finally {
      setBusy(false);
    }
  };

  if (phase === 'loading') {
    return <p>Loading the books.</p>;
  }
  if (phase === 'error') {
    return (
      <div className="reconcile">
        <p role="alert" className="error-line">
          Error. {loadError}
        </p>
      </div>
    );
  }

  return (
    <div className="reconcile">
      {actionError && (
        <p role="alert" className="error-line">
          {actionError}
        </p>
      )}
      {finished && (
        <p role="status" className="ok-line">
          Reconciled {finished.accountName} through {appDate(finished.statementEndDate)}: difference {formatMoney(toCents(finished.difference))}.
        </p>
      )}
      {undone && (
        <p role="status" className="ok-line">
          Reconciliation through {appDate(undone)} undone.
        </p>
      )}

      <div className="panel">
        <div className="form-grid">
          <label>
            Account
            <select
              aria-label="Account"
              value={accountId}
              onChange={(e) => {
                setAccountId(e.target.value);
                setFinished(null);
                setActionError('');
              }}
            >
              {accounts.map((account) => (
                <option key={account.accountId} value={account.accountId}>
                  {account.code} — {account.name}
                </option>
              ))}
            </select>
          </label>
          <label>
            Statement end date
            <input
              aria-label="Statement end date"
              type="date"
              value={endDate}
              onChange={(e) => {
                setEndDate(e.target.value);
                setFinished(null);
                setActionError('');
              }}
            />
          </label>
          <label>
            Statement ending balance
            <input
              aria-label="Statement ending balance"
              type="text"
              inputMode="decimal"
              value={endingBalance}
              onChange={(e) => {
                setEndingBalance(e.target.value);
                setFinished(null);
                setActionError('');
              }}
            />
          </label>
        </div>

        {linesError && (
          <p role="alert" className="error-line">
            {linesError}
          </p>
        )}
        {!accountId || !isoEndDate ? (
          <p className="muted">Pick an account and a statement end date to list the posted lines.</p>
        ) : lines === null && !linesError ? (
          <p className="muted">Loading the lines.</p>
        ) : lines !== null && lines.length === 0 ? (
          <p className="muted">No posted lines on this account up to the statement end date.</p>
        ) : lines !== null ? (
          <table className="data-grid">
            <thead>
              <tr>
                <th>Cleared</th>
                <th>Date</th>
                <th>Memo</th>
                <th>Amount</th>
              </tr>
            </thead>
            <tbody>
              {lines.map((line) => (
                <tr key={line.entryId}>
                  <td>
                    <label className="tick">
                      <input
                        type="checkbox"
                        aria-label={`Cleared ${line.date} ${line.memo}`}
                        checked={cleared.has(line.entryId)}
                        onChange={() => toggle(line.entryId)}
                      />
                    </label>
                  </td>
                  <td className="mono">{appDate(line.date)}</td>
                  <td>{line.memo}</td>
                  <td className="num">{formatMoney(toCents(line.amount))}</td>
                </tr>
              ))}
            </tbody>
          </table>
        ) : null}

        <p className="row-bar">
          Cleared {formatMoney(clearedCents)} · Statement{' '}
          {statementCents === null ? '—' : formatMoney(statementCents)} · Difference{' '}
          {differenceCents === null ? '—' : formatMoney(differenceCents)}
        </p>

        <div className="row-bar">
          <button type="button" className="btn btn-primary" disabled={!canFinish} onClick={() => void onFinish()}>
            Finish reconciliation
          </button>
          {reconciled && (
            <button type="button" className="btn btn-quiet" disabled={!canUndo} onClick={() => void onUndo()}>
              Undo reconciliation
            </button>
          )}
          {!canFinish && differenceCents !== 0 && (
            <p className="muted">Finish stays off until the difference is $0.00.</p>
          )}
        </div>
      </div>
    </div>
  );
}
