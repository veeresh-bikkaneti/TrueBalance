import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, expect, it, vi } from 'vitest';

import { AccountKindPanel } from './AccountKindPanel';

// The shape GET /api/ledger/account-kinds answers (AccountKindRouteTests).
const row = {
  accountId: 'a1', code: '1600', name: 'Shop equipment', type: 'asset', kind: 'notSure',
  choices: ['bank', 'receivable', 'inventory', 'fixedAsset', 'accumulatedDepreciation', 'notSure'],
};

afterEach(() => vi.unstubAllGlobals());

it('offers only kinds that fit the account, explains each one, and saves the pick', async () => {
  const puts: unknown[] = [];
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (init?.method === 'PUT') puts.push([url, JSON.parse(String(init.body))]);
    return new Response(JSON.stringify(init?.method === 'PUT' ? { saved: 'a1' } : [row]), { status: 200, headers: { 'Content-Type': 'application/json' } });
  }));
  const onSaved = vi.fn(async () => {});
  render(<AccountKindPanel onSaved={onSaved} />);
  fireEvent.change(await screen.findByLabelText('Account'), { target: { value: 'a1' } });

  expect(screen.getAllByRole('radio')).toHaveLength(6);
  expect(screen.queryByRole('radio', { name: 'Credit card' })).toBeNull();
  expect(screen.getByText('Wear on equipment, written down each year')).toBeTruthy();
  expect((screen.getByRole('radio', { name: 'Not sure' }) as HTMLInputElement).checked).toBe(true);

  fireEvent.click(screen.getByRole('radio', { name: 'Fixed asset' }));
  fireEvent.click(screen.getByRole('button', { name: 'Save kind' }));
  await waitFor(() => expect(onSaved).toHaveBeenCalled());
  expect(puts).toEqual([['/api/ledger/accounts/a1/kind', { kind: 'fixedAsset' }]]);
  expect((await screen.findByRole('status')).textContent).toContain('1600 Shop equipment is now Fixed asset.');
});

it('lets an added expense account be marked as meals', async () => {
  const meals = { accountId: 'a2', code: '6900', name: 'Team lunches', type: 'expense', kind: 'notSure', choices: ['meals', 'notSure'] };
  vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify([meals]), { status: 200, headers: { 'Content-Type': 'application/json' } })));
  render(<AccountKindPanel onSaved={async () => {}} />);
  fireEvent.change(await screen.findByLabelText('Account'), { target: { value: 'a2' } });

  expect(screen.getByRole('radio', { name: 'Meals' })).toBeTruthy();
  expect(screen.getByText(/Type: Expense\. You only see kinds that fit an expense\./)).toBeTruthy();
});
