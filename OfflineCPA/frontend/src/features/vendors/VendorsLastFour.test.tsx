import { fireEvent, render, screen, waitFor } from '@testing-library/react';

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { resetVaultStatusForTests } from '../../shared/vaultStatus';

import { VendorsScreen } from './VendorsScreen';

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

beforeEach(() => {
  resetVaultStatusForTests();
});

afterEach(() => {
  vi.unstubAllGlobals();
  resetVaultStatusForTests();
});

/** Opens the books, lists no vendors, and records every POST body sent to /vendors. */
function stubVendorApi() {
  const posted: Record<string, unknown>[] = [];
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (String(url).endsWith('/vault/status')) return json({ created: true, unlocked: true });
    if (String(url).endsWith('/vendors') && init?.method === 'POST') {
      posted.push(JSON.parse(String(init.body)));
      // The real POST answer shape (VendorEndpoints): one row with its warning.
      return json({ id: '1', name: 'Pat Example', issue1099: false, taxIdType: 'ssn', taxIdLastFour: '6789', warning: null });
    }
    return json({ vendors: [] });
  }));
  return posted;
}

async function fillAndAdd(taxIdValue: string, w9Date?: string) {
  render(<VendorsScreen routes={[]} />);
  await screen.findByRole('heading', { name: 'Add a vendor' });
  fireEvent.change(screen.getByLabelText('Name'), { target: { value: 'Pat Example' } });
  fireEvent.change(screen.getByLabelText('Tax ID type'), { target: { value: 'ssn' } });
  fireEvent.change(screen.getByLabelText('Tax ID (full number or last four)'), { target: { value: taxIdValue } });
  if (w9Date) fireEvent.change(screen.getByLabelText('W-9 received'), { target: { value: w9Date } });
  fireEvent.click(screen.getByRole('button', { name: 'Add a vendor' }));
}

describe('VendorsScreen typed W-9 details', () => {
  it('sends exactly four digits as the last four, with the W-9 date, and no full number', async () => {
    const posted = stubVendorApi();

    await fillAndAdd('6789', '2026-03-01');

    await waitFor(() => expect(posted).toHaveLength(1));
    expect(posted[0]).toMatchObject({
      name: 'Pat Example',
      taxIdType: 'ssn',
      taxId: null,
      taxIdLastFour: '6789',
      tax: { w9ReceivedOn: '2026-03-01' },
    });
  });

  it('still sends a full number as the tax ID, not as the last four', async () => {
    const posted = stubVendorApi();

    await fillAndAdd('123-45-6789');

    await waitFor(() => expect(posted).toHaveLength(1));
    expect(posted[0]).toMatchObject({ taxId: '123-45-6789', taxIdLastFour: null });
    expect(posted[0]).not.toHaveProperty('tax');
  });

  it('shows the hint that explains the four-digit option', async () => {
    stubVendorApi();
    render(<VendorsScreen routes={[]} />);
    expect(await screen.findByText(/only the last four digits for a W-9 typed by hand/)).toBeTruthy();
  });
});
