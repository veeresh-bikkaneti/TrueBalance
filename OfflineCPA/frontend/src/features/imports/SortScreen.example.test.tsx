import { act, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { Route } from '../../shared/route';
import { SortScreen } from './SortScreen';

const routes: Route[] = [
  { path: '/vault', label: 'Lock them', order: 20, section: 'setup', icon: () => null, component: () => null },
];
const bank = { accountId: 'dddddddd-dddd-dddd-dddd-dddddddddddd', code: '1000', name: 'Checking', balance: 10, type: 'asset', isActive: true, accountKind: 'bank' };

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

afterEach(() => {
  vi.unstubAllGlobals();
  window.sessionStorage.clear();
});

/** Opens a CSV batch, which shows the bank column step with its example panel. Fake data only. */
async function openColumnStep() {
  vi.stubGlobal('fetch', vi.fn(async (url: string) => {
    if (url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 'queued' }]);
    if (url === '/api/ledger/accounts') return json([bank]);
    return json({ error: 'unexpected' }, 500);
  }));
  render(<SortScreen routes={routes} />);
  fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
  await screen.findByLabelText('Bank name');
}

describe('SortScreen example panel', () => {
  it('shows the example on the bank column step, marked as never saved', async () => {
    await openColumnStep();
    expect(screen.getByText('Example')).toBeTruthy();
    expect(screen.getByText('Never saved, never sent.')).toBeTruthy();
    expect(document.querySelector('.example-panel')?.textContent).toContain('A minus sign');
  });

  it.each([
    ['Bank name', 'bk-head'],
    ['Date column', 'bk-date'],
    ['Description column', 'bk-desc'],
    ['Amount column', 'bk-amt'],
  ])('lights the sample box for %s while that field has focus', async (label, boxId) => {
    await openColumnStep();
    const box = document.getElementById(boxId);
    const field = screen.getByLabelText(label);
    expect(box).toBeTruthy();
    expect(box?.classList.contains('is-lit')).toBe(false);
    act(() => field.focus());
    expect(box?.classList.contains('is-lit')).toBe(true);
    act(() => field.blur());
    expect(box?.classList.contains('is-lit')).toBe(false);
  });
});
