import { fireEvent, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { Route } from '../../shared/route';
import { resetVaultStatusForTests } from '../../shared/vaultStatus';
import type { VendorRow } from './api';
import { VendorsScreen } from './VendorsScreen';

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

const step2: Route = {
  path: '/vault',
  label: 'Lock them',
  order: 20,
  section: 'setup', icon: () => null,
  component: () => null,
};

const secret = '123-45-6789';

beforeEach(() => {
  resetVaultStatusForTests();
});

afterEach(() => {
  vi.unstubAllGlobals();
  resetVaultStatusForTests();
});

describe('VendorsScreen', () => {
  it('saves nothing while the books are locked and links to step 2', async () => {
    const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
      if (init?.method === 'POST') return json({ error: 'should not save' }, 500);
      if (String(url).endsWith('/vault/status')) return json({ created: true, unlocked: false });
      return json({ vendors: [] });
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<VendorsScreen routes={[step2]} />);
    expect(await screen.findByRole('heading', { name: 'Open your books to save a tax ID' })).toBeTruthy();
    expect(screen.getByText(/Nothing was saved/)).toBeTruthy();
    expect(screen.getByRole('link', { name: 'Open my books' }).getAttribute('href')).toBe('#/vault');
    expect(screen.queryByLabelText('Tax ID')).toBeNull();
    expect(fetchMock.mock.calls.some((call) => String(call[0]).includes('/vendors'))).toBe(false);
  });

  it('shows only the masked tax id and clears the password field after add', async () => {
    let vendors: VendorRow[] = [];
    vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
      if (String(url).endsWith('/vault/status')) return json({ created: true, unlocked: true });
      if (String(url).endsWith('/vendors') && init?.method === 'POST') {
        vendors = [{ id: '1', name: 'Pat Example', issue1099: true, taxIdType: 'ssn', taxIdLastFour: '6789' }];
        return json(vendors[0]);
      }
      if (String(url).endsWith('/vendors/1') && init?.method === 'PUT') {
        vendors = [{ ...vendors[0], name: 'Pat Edited', issue1099: false }];
        return json(vendors[0]);
      }
      return json({ vendors });
    }));

    render(<VendorsScreen routes={[]} />);
    expect(await screen.findByRole('heading', { name: '1099 vendors' })).toBeTruthy();
    expect(screen.getByText('A full tax ID is never shown on screen, in a log, or in any export.')).toBeTruthy();

    fireEvent.change(screen.getByLabelText('Name'), { target: { value: 'Pat Example' } });
    fireEvent.click(screen.getByLabelText('May need a 1099'));
    fireEvent.change(screen.getByLabelText('Tax ID type'), { target: { value: 'ssn' } });
    fireEvent.change(screen.getByLabelText('Tax ID'), { target: { value: secret } });
    fireEvent.click(screen.getByRole('button', { name: 'Add a vendor' }));

    expect(await screen.findByText('***-**-6789')).toBeTruthy();
    expect(screen.getByText('Yes')).toBeTruthy();
    expect(document.body.textContent).not.toContain(secret);
    expect((screen.getByLabelText('Tax ID') as HTMLInputElement).value).toBe('');
    expect((screen.getByLabelText('Tax ID') as HTMLInputElement).type).toBe('password');

    fireEvent.click(screen.getByRole('button', { name: 'Edit' }));
    fireEvent.change(screen.getByLabelText('Name', { selector: '#vendor-edit-name' }), { target: { value: 'Pat Edited' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText('Pat Edited')).toBeTruthy();
    expect(screen.getByText('No')).toBeTruthy();
  });
});