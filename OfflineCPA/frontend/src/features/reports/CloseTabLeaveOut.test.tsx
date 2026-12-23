import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { ReportsScreen } from './ReportsScreen';

/**
 * BG-253: Close the year must write a real leave-out before Lock enables.
 * The body is the route's `{ leftOut, reason }`. A tick with no reason, or a paper
 * the server still calls unimported, keeps Lock off.
 */

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

afterEach(() => {
  vi.unstubAllGlobals();
});

interface Call {
  url: string;
  method: string;
  body: unknown;
}

interface Paper {
  id: string;
  fileName: string;
  format: string;
  read: string;
  mask: string;
  identify: string;
  layout: string;
  ready: string;
  suggestedKindId: string | null;
  suggestedScore: number;
  matchedTemplateName: string | null;
  status: string;
  errorMessage: string | null;
  leftOutOnPurpose: boolean;
  kindId: string | null;
  leftOutReason: string | null;
}

function paper(id: string, fileName: string, reason: string | null): Paper {
  const leftOut = reason !== null;
  return {
    id,
    fileName,
    format: 'csv',
    read: 'done',
    mask: 'done',
    identify: 'needsYou',
    layout: 'notReached',
    ready: 'done',
    suggestedKindId: null,
    suggestedScore: 0,
    matchedTemplateName: null,
    status: leftOut ? 'Left out' : 'Needs you',
    errorMessage: null,
    leftOutOnPurpose: leftOut,
    kindId: null,
    leftOutReason: reason,
  };
}

function install(reasons: Map<string, string>, held: Set<string> = new Set()) {
  const calls: Call[] = [];
  vi.stubGlobal(
    'fetch',
    vi.fn(async (url: string, init?: RequestInit) => {
      const call: Call = {
        url: String(url),
        method: init?.method ?? 'GET',
        body: typeof init?.body === 'string' ? JSON.parse(init.body) : undefined,
      };
      calls.push(call);
      if (call.url.includes('/api/books/settings')) {
        return json({ kinds: [], current: { kind: 'household', taxYear: 2026 } });
      }
      if (call.url.includes('format=json')) {
        return json({
          report: {
            name: 'profit-and-loss',
            title: 'Profit and loss',
            periodLabel: 'Tax year 2026',
            columns: ['Name', 'Amount'],
            rows: [],
          },
          warnings: [],
        });
      }
      if (call.url.includes('/api/ledger/periods')) return json([]);
      if (call.url === '/api/papers') {
        return json([
          paper('p1', 'half-added.csv', reasons.get('p1') ?? null),
          paper('p2', 'other-paper.csv', reasons.get('p2') ?? null),
        ]);
      }
      const leftOut = /^\/api\/papers\/(p1|p2)\/left-out$/.exec(call.url);
      if (leftOut && call.method === 'POST') {
        const body = call.body as { leftOut?: boolean; reason?: string };
        const id = leftOut[1];
        if (body.leftOut) {
          const reason = typeof body.reason === 'string' ? body.reason.trim() : '';
          if (!reason) return json({ error: 'Give a short reason for leaving this paper out.' }, 400);
          // A held id accepts the body but stays unimported, so Lock cannot follow a local tick.
          if (!held.has(id)) reasons.set(id, reason);
        } else {
          reasons.delete(id);
        }
        const reason = reasons.get(id) ?? null;
        return json({
          id,
          leftOutOnPurpose: reason !== null,
          leftOutReason: reason,
          status: reason !== null ? 'Left out' : 'Needs you',
        });
      }
      return json({ error: 'nope' }, 400);
    }),
  );
  return calls;
}

async function openCloseTab() {
  render(<ReportsScreen />);
  await screen.findByText('No rows in this range.');
  fireEvent.click(screen.getByRole('tab', { name: 'Close the year' }));
  await screen.findByText(/Unimported papers in your inbox \(2\)/);
}

const lockButton = () => screen.getByRole('button', { name: 'Lock calendar year 2026' }) as HTMLButtonElement;

describe('Close the year leave-out (BG-253)', () => {
  it('keeps Lock disabled while any paper is unticked or has no reason', async () => {
    const calls = install(new Map());
    await openCloseTab();

    expect(lockButton().disabled).toBe(true);

    fireEvent.click(screen.getByRole('checkbox', { name: /half-added\.csv/ }));
    fireEvent.click(screen.getByRole('checkbox', { name: /other-paper\.csv/ }));

    // A local tick is not a leave-out. Lock stays off, and nothing is posted.
    expect(lockButton().disabled).toBe(true);
    expect(calls.some((call) => call.url.includes('/left-out'))).toBe(false);

    fireEvent.change(screen.getByRole('textbox', { name: 'Reason for leaving out half-added.csv' }), {
      target: { value: '   ' },
    });
    fireEvent.click(screen.getByRole('checkbox', { name: /half-added\.csv/ }));
    expect(lockButton().disabled).toBe(true);
    expect(calls.some((call) => call.url.includes('/left-out'))).toBe(false);

    fireEvent.change(screen.getByRole('textbox', { name: 'Reason for leaving out half-added.csv' }), {
      target: { value: 'Personal, not business' },
    });
    fireEvent.click(screen.getByRole('checkbox', { name: /half-added\.csv/ }));

    await waitFor(() => {
      expect(calls.some((call) => call.url === '/api/papers/p1/left-out')).toBe(true);
    });
    // The other paper is still unticked, so the year cannot lock.
    expect(lockButton().disabled).toBe(true);
  });

  it('posts { leftOut, reason } and enables Lock only after every paper is left out on the server', async () => {
    const reasons = new Map<string, string>();
    const held = new Set<string>(['p2']);
    const calls = install(reasons, held);
    await openCloseTab();

    fireEvent.change(screen.getByRole('textbox', { name: 'Reason for leaving out half-added.csv' }), {
      target: { value: 'Personal, not business' },
    });
    fireEvent.click(screen.getByRole('checkbox', { name: /half-added\.csv/ }));
    await waitFor(() => {
      const first = calls.find((call) => call.url === '/api/papers/p1/left-out');
      expect(first?.method).toBe('POST');
      expect(first?.body).toEqual({ leftOut: true, reason: 'Personal, not business' });
    });
    expect(lockButton().disabled).toBe(true);

    fireEvent.change(screen.getByRole('textbox', { name: 'Reason for leaving out other-paper.csv' }), {
      target: { value: 'Duplicate of another file' },
    });
    fireEvent.click(screen.getByRole('checkbox', { name: /other-paper\.csv/ }));

    await waitFor(() => {
      const second = calls.find((call) => call.url === '/api/papers/p2/left-out');
      expect(second?.method).toBe('POST');
      expect(second?.body).toEqual({ leftOut: true, reason: 'Duplicate of another file' });
    });
    // The server kept p2 unimported, so a ticked box still cannot enable Lock.
    expect(lockButton().disabled).toBe(true);

    held.delete('p2');
    fireEvent.click(screen.getByRole('checkbox', { name: /other-paper\.csv/ }));

    await waitFor(() => {
      expect(lockButton().disabled).toBe(false);
    });

    fireEvent.click(screen.getByRole('checkbox', { name: /other-paper\.csv/ }));
    await waitFor(() => {
      const p2Calls = calls.filter((call) => call.url === '/api/papers/p2/left-out');
      const untick = p2Calls[p2Calls.length - 1];
      expect(untick?.body).toEqual({ leftOut: false });
      expect(lockButton().disabled).toBe(true);
    });
  });
});
