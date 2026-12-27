import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, expect, it, vi } from 'vitest';

import { CostOfGoodsPartThree } from './CostOfGoodsPartThree';

// The shape GET /api/reports/cost-of-goods answers (CostOfGoodsRouteTests).
const saved = {
  year: 2026, applies: true, purchases: 9500, method: null, methodChanged: null,
  openingInventory: 0, labor: 0, materials: 0, otherCosts: 0, closingInventory: 0, line40: 9500, line42: 9500,
};
const calls: { method: string; body: unknown }[] = [];
const install = (answer: object) =>
  vi.stubGlobal('fetch', vi.fn(async (_url: string, init?: RequestInit) => {
    calls.push({ method: init?.method ?? 'GET', body: init?.body ? JSON.parse(String(init.body)) : null });
    return new Response(JSON.stringify(init?.method === 'PUT' ? { saved: 2026 } : answer), { status: 200, headers: { 'Content-Type': 'application/json' } });
  }));

afterEach(() => {
  vi.unstubAllGlobals();
  calls.length = 0;
});

it('adds typed inventory to posted purchases and saves it for the year', async () => {
  install(saved);
  const onSaved = vi.fn();
  render(<CostOfGoodsPartThree year={2026} onSaved={onSaved} />);
  fireEvent.change(await screen.findByLabelText('Line 35 · Inventory at start of year'), { target: { value: '4,000.00' } });
  fireEvent.change(screen.getByLabelText('Line 37 · Cost of labor'), { target: { value: '1200' } });
  fireEvent.change(screen.getByLabelText('Line 38 · Materials and supplies'), { target: { value: '300' } });
  fireEvent.change(screen.getByLabelText('Line 41 · Inventory at end of year'), { target: { value: '3000' } });
  fireEvent.click(screen.getByLabelText('Cost'));
  expect(screen.getByText('Save to update line 42.')).toBeTruthy();

  fireEvent.click(screen.getByRole('button', { name: 'Save Part III' }));
  await waitFor(() => expect(onSaved).toHaveBeenCalled());
  expect(calls.find((call) => call.method === 'PUT')).toEqual({
    method: 'PUT',
    body: { method: 'cost', methodChanged: null, openingInventory: 4000, labor: 1200, materials: 300, otherCosts: 0, closingInventory: 3000 },
  });
});

it('will not save an amount it cannot read, and stays away from books with no line 4', async () => {
  install(saved);
  const view = render(<CostOfGoodsPartThree year={2026} onSaved={() => {}} />);
  fireEvent.change(await screen.findByLabelText('Line 37 · Cost of labor'), { target: { value: '-5' } });
  expect(screen.getByRole('alert').textContent).toContain('Line 37');
  expect((screen.getByRole('button', { name: 'Save Part III' }) as HTMLButtonElement).disabled).toBe(true);
  view.unmount();

  install({ ...saved, applies: false });
  const none = render(<CostOfGoodsPartThree year={2026} onSaved={() => {}} />);
  await waitFor(() => expect(calls.length).toBe(2));
  expect(none.container.textContent).toBe('');
});

it("shows the server's line 42, not a sum of the boxes, and reads it again after a save", async () => {
  // The server figure differs from 0 + 9,500 on purpose.
  install({ ...saved, line40: 9700, line42: 9100 });
  render(<CostOfGoodsPartThree year={2026} onSaved={() => {}} />);
  expect((await screen.findByText(/goes to line 4/)).textContent).toContain('Line 40 (35 through 39): $9,700.00 · Line 42 (40 minus 41): $9,100.00');
  expect(screen.queryByText('Save to update line 42.')).toBeNull();

  fireEvent.change(screen.getByLabelText('Line 37 · Cost of labor'), { target: { value: '50' } });
  expect(screen.getByText('Save to update line 42.')).toBeTruthy();

  install({ ...saved, labor: 50, line40: 9550, line42: 9550 });
  fireEvent.click(screen.getByRole('button', { name: 'Save Part III' }));
  await waitFor(() => expect(screen.getByText(/goes to line 4/).textContent).toContain('$9,550.00'));
  expect(screen.queryByText('Save to update line 42.')).toBeNull();
  expect(screen.getByText('Part III saved.')).toBeTruthy();
});
