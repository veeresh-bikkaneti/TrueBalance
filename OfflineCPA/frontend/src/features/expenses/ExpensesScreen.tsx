import { useCallback, useEffect, useState } from 'react';

import { ApiError } from '../../shared/api';

import {
  listAccounts,
  listExpenses,
  postExpense,
  updateExpense,
  type Account,
  type ExpenseRow,
} from './api';

import './expenses.css';

const errorText = (error: unknown) =>
  error instanceof ApiError ? error.message : 'Something went wrong. Try again.';

type Filter = 'all' | 'needs a category' | 'no receipt' | 'matched' | 'posted';

const FILTERS: Filter[] = ['all', 'needs a category', 'no receipt', 'matched', 'posted'];

const PAID_WITH: Record<ExpenseRow['paidWith'], string> = {
  BusinessCard: 'Business card',
  Cash: 'Cash',
  PersonalCard: 'Personal card',
};

/** The Expenses screen: filter the list, pick a category from the chart, choose the personal-card option, post. */
export function ExpensesScreen() {
  const [rows, setRows] = useState<ExpenseRow[]>([]);
  const [accounts, setAccounts] = useState<Account[]>([]);
  const [filter, setFilter] = useState<Filter>('all');
  const [error, setError] = useState('');
  const [done, setDone] = useState('');
  const [posting, setPosting] = useState<string | null>(null);

  const load = useCallback(async () => {
    try {
      const [list, accts] = await Promise.all([listExpenses(), listAccounts().catch(() => [] as Account[])]);
      setRows(list);
      setAccounts(accts);
      setError('');
    } catch (err) {
      setError(errorText(err));
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  const onCategory = async (id: string, categoryAccountId: string) => {
    try {
      await updateExpense(id, { categoryAccountId: categoryAccountId || null });
      await load();
    } catch (err) {
      setError(errorText(err));
    }
  };

  const onPurpose = async (id: string, purpose: string) => {
    try {
      await updateExpense(id, { purpose });
      await load();
    } catch (err) {
      setError(errorText(err));
    }
  };

  const onChoice = async (id: string, personalCardChoice: 'PayMeBackLater' | 'MoneyIPutIn') => {
    try {
      await updateExpense(id, { personalCardChoice });
      await load();
    } catch (err) {
      setError(errorText(err));
    }
  };

  const onPost = async (id: string) => {
    setPosting(id);
    setDone('');
    try {
      const result = await postExpense(id);
      setDone(result.posted ? 'Posted as a balanced entry.' : result.note);
      await load();
    } catch (err) {
      setError(errorText(err));
    } finally {
      setPosting(null);
    }
  };

  const visible = rows.filter((r) => {
    switch (filter) {
      case 'needs a category':
        return r.status !== 'Posted' && !r.categoryAccountId && r.status !== 'Matched';
      case 'no receipt':
        return !r.receiptKept;
      case 'matched':
        return r.status === 'Matched';
      case 'posted':
        return r.status === 'Posted';
      default:
        return true;
    }
  });

  const counts = {
    all: rows.length,
    'needs a category': rows.filter((r) => r.status !== 'Posted' && !r.categoryAccountId && r.status !== 'Matched').length,
    'no receipt': rows.filter((r) => !r.receiptKept).length,
    matched: rows.filter((r) => r.status === 'Matched').length,
    posted: rows.filter((r) => r.status === 'Posted').length,
  };

  return (
    <div className="expenses">
      {error && <p role="alert" className="error-line">{error}</p>}
      {done && <p className="ok-line">{done}</p>}

      <div className="filters" role="group" aria-label="Filter expenses">
        {FILTERS.map((f) => (
          <button
            key={f}
            type="button"
            className={filter === f ? 'fchip active' : 'fchip'}
            aria-pressed={filter === f}
            onClick={() => setFilter(f)}
          >
            {f} ({counts[f]})
          </button>
        ))}
      </div>

      <table className="data-grid">
        <thead>
          <tr>
            <th>Date</th>
            <th>Paid to</th>
            <th>Amount</th>
            <th>Purpose</th>
            <th>Paid with</th>
            <th>Receipt</th>
            <th>Category</th>
            <th>Status</th>
            <th />
          </tr>
        </thead>
        <tbody>
          {visible.map((r) => (
            <tr key={r.id}>
              <td className="mono">{r.date}</td>
              <td>{r.paidTo}</td>
              <td className="mono">{r.amount.toFixed(2)}</td>
              <td>
                <input
                  aria-label={`Purpose for ${r.paidTo}`}
                  value={r.purpose}
                  placeholder="Business purpose"
                  onBlur={(e) => {
                    if (e.target.value !== r.purpose) void onPurpose(r.id, e.target.value);
                  }}
                />
              </td>
              <td>
                {PAID_WITH[r.paidWith]}
                {r.paidWith === 'PersonalCard' && r.status !== 'Posted' && (
                  <span className="choice-row">
                    <button
                      type="button"
                      className={r.personalCardChoice === 'PayMeBackLater' ? 'fchip active' : 'fchip'}
                      aria-pressed={r.personalCardChoice === 'PayMeBackLater'}
                      onClick={() => void onChoice(r.id, 'PayMeBackLater')}
                    >
                      Pay me back later
                    </button>
                    <button
                      type="button"
                      className={r.personalCardChoice === 'MoneyIPutIn' ? 'fchip active' : 'fchip'}
                      aria-pressed={r.personalCardChoice === 'MoneyIPutIn'}
                      onClick={() => void onChoice(r.id, 'MoneyIPutIn')}
                    >
                      Count it as money I put in
                    </button>
                  </span>
                )}
              </td>
              <td>
                <span className={`status-pill ${r.receiptKept ? 'ok' : 'warn'}`}>{r.receiptKept ? 'kept' : 'no'}</span>
              </td>
              <td>
                {r.status === 'Matched' ? (
                  <span className="muted">attaches to the card line</span>
                ) : (
                  <select
                    aria-label={`Category for ${r.paidTo}`}
                    value={r.categoryAccountId ?? ''}
                    disabled={r.status === 'Posted'}
                    onChange={(e) => void onCategory(r.id, e.target.value)}
                  >
                    <option value="">Pick a category…</option>
                    {accounts.map((a) => (
                      <option key={a.accountId} value={a.accountId}>
                        {a.code} {a.name}
                      </option>
                    ))}
                  </select>
                )}
              </td>
              <td>
                <span className={`status-pill ${r.status === 'Posted' ? 'ok' : r.status === 'Matched' ? 'warn' : ''}`}>
                  {r.status === 'Matched' ? 'Matches a card line already in your books' : r.status}
                </span>
              </td>
              <td>
                {r.status !== 'Posted' && r.status !== 'Matched' && (
                  <button
                    type="button"
                    className="btn btn-primary"
                    disabled={posting === r.id || !r.categoryAccountId || !r.purpose}
                    onClick={() => void onPost(r.id)}
                  >
                    Post
                  </button>
                )}
              </td>
            </tr>
          ))}
          {visible.length === 0 && (
            <tr><td colSpan={9} className="muted">No expenses here. Drop an expense report or a receipt into the Paper inbox.</td></tr>
          )}
        </tbody>
      </table>
    </div>
  );
}
