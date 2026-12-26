import { render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { ContractLabor } from './ContractLabor';

afterEach(() => vi.unstubAllGlobals());

describe('ContractLabor', () => {
  it('says how many line 11 amounts need a look', async () => {
    const body = {
      year: 2026,
      total: 5400,
      rows: [
        { paidTo: 'Sample vendor B', amount: 5300, status: 'Exempt: corporation' },
        { paidTo: '-', amount: 100, status: 'No vendor linked' },
      ],
    };
    vi.stubGlobal('fetch', vi.fn(async () =>
      new Response(JSON.stringify(body), { status: 200, headers: { 'Content-Type': 'application/json' } })));
    render(<ContractLabor year={2026} />);
    expect(await screen.findByText('1 amount(s) on line 11 need a look before your CPA.')).toBeTruthy();
  });
});
