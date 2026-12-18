import { api } from '../../shared/api';

// Home reads only the fields it counts; a feature may not import another feature's types.
interface Batch {
  id: string;
  status: 'queued' | 'staged' | 'failed';
}
interface Row {
  row: { status: 'pending' | 'duplicate' | 'posted' | 'discarded' };
  bookedEntryId?: string | null;
}
interface Expense {
  status: 'needsDetails' | 'needsPaidWith' | 'matched' | 'readyToPost' | 'posted';
  categoryAccountId: string | null;
  creditAccountId?: string | null;
}

export interface Waiting {
  lines: number;
  expenses: number;
  papers: number;
  hasOpeningBalances: boolean;
  hasStatement: boolean;
}

/** Counts what is waiting. Any failed read rejects: a wrong "all caught up" is worse than an error. */
export async function countWaiting(): Promise<Waiting> {
  const [batches, expenses, papers, opening] = await Promise.all([
    api<Batch[]>('/imports'),
    api<Expense[]>('/expenses'),
    api<{ status: string }[]>('/papers'),
    api<{ lines: unknown[] }>('/ledger/opening-balances'),
  ]);
  const staged = batches.filter((b) => b.status === 'staged');
  const rows = (await Promise.all(staged.map((b) => api<Row[]>(`/imports/${b.id}/rows`)))).flat();
  return {
    // Pending or flagged as a duplicate: both still need a person. A line whose other side is already booked
    // still waits until someone clicks Match, so Sort and post shows it and Home counts it.
    lines: rows.filter((e) => ['pending', 'duplicate'].includes(e.row.status)).length,
    expenses: expenses.filter(
      (e) => e.status !== 'posted' && e.status !== 'matched' && (e.status !== 'readyToPost' || !e.categoryAccountId || !e.creditAccountId),
    ).length,
    papers: papers.filter((p) => p.status === 'Needs you').length,
    hasOpeningBalances: opening.lines.length > 0,
    hasStatement: batches.length > 0,
  };
}
