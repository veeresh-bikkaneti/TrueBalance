import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import type { Route } from '../../shared/route';

import { resetVaultStatusForTests } from '../../shared/vaultStatus';

import type { VendorRow } from './api';

import { VendorsScreen } from './VendorsScreen';

import { appDate } from '../../shared/dates';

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
    expect(screen.queryByLabelText('Tax ID (full number or last four)')).toBeNull();
    expect(fetchMock.mock.calls.some((call) => String(call[0]).includes('/vendors'))).toBe(false);
  });

  it('shows only the masked tax id and clears the password field after add', async () => {
    let vendors: VendorRow[] = [];
    vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
      if (String(url).endsWith('/vault/status')) return json({ created: true, unlocked: true });
      if (String(url).endsWith('/vendors') && init?.method === 'POST') {
        vendors = [{ id: '1', name: 'Pat Example', issue1099: true, taxIdType: 'ssn', taxIdLastFour: '6789' }];
        // The POST answers the row and a warning (VendorEndpoints).
        return json({ ...vendors[0], warning: 'Another vendor has the same name and last four digits.' });
      }
      if (String(url).endsWith('/vendors/1') && init?.method === 'PUT') {
        vendors = [{ ...vendors[0], name: 'Pat Edited', issue1099: false }];
        return json(vendors[0]);
      }
      return json({ vendors });
    }));

    render(<VendorsScreen routes={[]} />);
    expect(await screen.findByRole('heading', { name: 'Vendors' })).toBeTruthy();
    expect(screen.getByText('A full tax ID is never shown on screen, in a log, or in any export.')).toBeTruthy();

    fireEvent.change(screen.getByLabelText('Name'), { target: { value: 'Pat Example' } });
    fireEvent.click(screen.getByLabelText('May need a 1099'));
    fireEvent.change(screen.getByLabelText('Tax ID type'), { target: { value: 'ssn' } });
    fireEvent.change(screen.getByLabelText('Tax ID (full number or last four)'), { target: { value: secret } });
    fireEvent.click(screen.getByRole('button', { name: 'Add a vendor' }));

    expect(await screen.findByText('***-**-6789')).toBeTruthy();
    expect(screen.getByText('Yes')).toBeTruthy();
    expect(screen.getByRole('status').textContent).toBe('Another vendor has the same name and last four digits.');
    // Exact match: the list note also mentions the paper W-9, so a regex would find two.
    expect(screen.getByText('The full number stays on the paper W-9.')).toBeTruthy();
    expect(document.body.textContent).not.toContain(secret);
    expect((screen.getByLabelText('Tax ID (full number or last four)') as HTMLInputElement).value).toBe('');
    expect((screen.getByLabelText('Tax ID (full number or last four)') as HTMLInputElement).type).toBe('password');

    fireEvent.click(screen.getByRole('button', { name: 'Edit' }));
    fireEvent.change(screen.getByLabelText('Name', { selector: '#vendor-edit-name' }), { target: { value: 'Pat Edited' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText('Pat Edited')).toBeTruthy();
    expect(screen.getByText('No')).toBeTruthy();
  });
});

describe('VendorsScreen person names', () => {
  it('shows a person as a name token and leaves the business name readable', async () => {
    const person = '[NAME fp:0123456789abcdef]';
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      if (String(url).endsWith('/vault/status')) return json({ created: true, unlocked: true });
      return json({
        vendors: [
          { id: '1', name: person, issue1099: false, taxIdType: null, taxIdLastFour: null },
          { id: '2', name: 'Northwind Studio', issue1099: false, taxIdType: null, taxIdLastFour: null },
        ],
      });
    }));

    render(<VendorsScreen routes={[]} />);
    expect(await screen.findByText(person)).toBeTruthy();
    expect(screen.getByText('Northwind Studio')).toBeTruthy();
    expect(document.body.textContent).not.toContain('Sam Rivera');

    fireEvent.click(screen.getAllByRole('button', { name: 'Edit' })[0]);
    expect(screen.getByRole('heading', { name: `Edit ${person}` })).toBeTruthy();
    expect((screen.getByLabelText('Name', { selector: '#vendor-edit-name' }) as HTMLInputElement).value).toBe(person);
  });
});

describe('VendorsScreen 1099 summary tab', () => {
  const thisYear = new Date().getFullYear();
  const prevYear = thisYear - 1;

  const summary = {
    year: thisYear,
    limit: 2000,
    limitSource: 'https://www.irs.gov/pub/irs-pdf/i1099mec.pdf',
    vendors: [
      { vendorId: 'v1', name: 'Acme Design', issue1099: true, taxIdType: 'ein', taxIdLastFour: '4821', countedTotal: 2000, cardTotal: 0, hasNotKnown: false, payments: [{ entryId: 'e9', date: '2026-02-01', amount: 2000, paidBy: 'notKnown', reversed: false }] },
      { vendorId: 'v2', name: 'Pat Example', issue1099: true, taxIdType: null, taxIdLastFour: null, countedTotal: 500.5, cardTotal: 300, hasNotKnown: true },
      { vendorId: 'v3', name: 'Card Only Co', issue1099: true, taxIdType: 'ssn', taxIdLastFour: '6789', countedTotal: 0, cardTotal: 450, hasNotKnown: false },
      { vendorId: 'v4', name: 'Not Marked Ltd', issue1099: false, taxIdType: null, taxIdLastFour: null, countedTotal: 9000, cardTotal: 0, hasNotKnown: false },
    ],
  };

  interface Call {
    url: string;
    method: string;
    body: unknown;
  }

  const installSummary = (extra?: (call: Call) => Response | null) => {
    const calls: Call[] = [];
    vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
      const call: Call = { url: String(url), method: init?.method ?? 'GET', body: init?.body ? JSON.parse(String(init.body)) as unknown : null };
      calls.push(call);
      const extraResponse = extra?.(call);
      if (extraResponse) return extraResponse;
      if (call.url.endsWith('/vault/status')) return json({ created: true, unlocked: true });
      if (call.url.includes('/vendors/1099')) return json(summary);
      if (call.url.endsWith('/vendors')) return json({ vendors: [] });
      return json({ error: 'unexpected' }, 500);
    }));
    return calls;
  };

  const openSummary = async () => {
    render(<VendorsScreen routes={[step2]} />);
    fireEvent.click(await screen.findByRole('tab', { name: '1099 summary' }));
  };

  it('renders the pills, masked tax ids, right-aligned amounts and the side panel', async () => {
    installSummary();
    await openSummary();

    expect(await screen.findByText('Acme Design')).toBeTruthy();
    // At exactly the limit the vendor needs a 1099.
    expect(screen.getByText('Needs a 1099')).toBeTruthy();
    expect(screen.getByText('Under the limit')).toBeTruthy();
    expect(screen.getByText('Card only')).toBeTruthy();
    expect(screen.getByText('Not marked for 1099')).toBeTruthy();

    expect(screen.getByText('EIN ••-•••4821')).toBeTruthy();
    expect(screen.getAllByText('Missing')).toHaveLength(2);
    expect(screen.getByText('SSN ••-•••6789')).toBeTruthy();

    expect(screen.getByText(`Paid in ${thisYear}`)).toBeTruthy();
    expect(screen.getByText('2000.00')).toBeTruthy();
    expect(screen.getByText('300.00')).toBeTruthy();
    expect(screen.getByText('450.00')).toBeTruthy();

    // The card-only row is dimmed.
    const cardRow = screen.getByText('Card Only Co').closest('tr') as HTMLElement;
    expect(cardRow.className).toContain('vendor-dim');

    // The not-known flag shows on its row.
    expect(screen.getByText("Some payments don't say how they were paid")).toBeTruthy();

    // Side panel.
    expect(screen.getByText(`1099 limit for ${thisYear}: $2000.00`)).toBeTruthy();
    expect(screen.getByText('Your tax-year data file, with its IRS link:')).toBeTruthy();
    expect(screen.getByText('https://www.irs.gov/pub/irs-pdf/i1099mec.pdf')).toBeTruthy();
    expect(screen.getByText('Card payments are shown but not counted: the card company reports those.')).toBeTruthy();
    expect(screen.getByText('Missing tax ID: add it on the List tab before you file')).toBeTruthy();
    expect(screen.getByText('The full number stays on the paper W-9.')).toBeTruthy();
  });

  it('shows the no-limit message and no Needs-a-1099 pill for a year without a limit', async () => {
    installSummary((call) => {
      if (call.url.includes(`/vendors/1099?year=${prevYear}`)) {
        return json({
          year: prevYear,
          limit: null,
          limitSource: null,
          vendors: [{ vendorId: 'v1', name: 'Acme Design', issue1099: true, taxIdType: 'ein', taxIdLastFour: '4821', countedTotal: 9000, cardTotal: 0, hasNotKnown: false, payments: [] }],
        });
      }
      return null;
    });
    await openSummary();
    await screen.findByText('Acme Design');

    fireEvent.click(screen.getByRole('button', { name: String(prevYear) }));
    expect(await screen.findByText('No 1099 limit in the tax-year data for this year')).toBeTruthy();
    expect(screen.queryByText('Needs a 1099')).toBeNull();
  });

  it('takes the year from the books tax year, not the computer clock', async () => {
    const booksYear = new Date().getFullYear() - 3;
    const calls = installSummary((call) => {
      if (call.url === '/api/books/settings') {
        return json({ kinds: [], current: { kind: 'sole-proprietor', taxYear: booksYear } });
      }
      if (call.url === `/api/vendors/1099?year=${booksYear}`) {
        return json({ year: booksYear, limit: 2000, limitSource: null, vendors: [] });
      }
      return null;
    });

    await openSummary();

    // The year buttons and the table caption come from the books, not from the clock.
    expect(await screen.findByRole('button', { name: String(booksYear) })).toBeTruthy();
    expect(screen.getByRole('button', { name: String(booksYear - 1) })).toBeTruthy();
    expect(
      await screen.findByText(`What was paid each vendor in ${booksYear}, from posted books`),
    ).toBeTruthy();
    expect(calls.some((call) => call.url === `/api/vendors/1099?year=${booksYear}`)).toBe(true);
  });

  it('lists suggestions for the selected vendor and posts the exact ticked count', async () => {
    const suggestions = {
      suggestions: [
        { entryId: 'e1', date: '2026-03-02', memo: 'ACME DESIGN LLC', amount: 1200, paidBy: 'bankOrCash', reversed: false },
        { entryId: 'e2', date: '2026-04-10', memo: 'Acme Design', amount: 800, paidBy: 'card', reversed: false },
        { entryId: 'e3', date: '2026-05-01', memo: 'ACME DESIGN old', amount: 0, paidBy: 'notKnown', reversed: true },
      ],
    };
    const calls = installSummary((call) => {
      if (call.url.includes('/payment-suggestions')) return json(suggestions);
      if (call.url.includes('/payments') && call.method === 'POST') return json({ linked: 2 });
      return null;
    });
    await openSummary();
    await screen.findByText('Acme Design');

    const row = screen.getByText('Acme Design').closest('tr') as HTMLElement;
    fireEvent.click(within(row).getByRole('button', { name: 'Link payments' }));

    expect(await screen.findByText('Link payments for Acme Design')).toBeTruthy();
    expect(screen.getByText('ACME DESIGN LLC')).toBeTruthy();
    expect(screen.getAllByText('Reversed').length).toBeGreaterThan(0);

    const linkButton = screen.getByRole('button', { name: 'Link 0 payments' }) as HTMLButtonElement;
    expect(linkButton.disabled).toBe(true);

    fireEvent.click(screen.getByRole('checkbox', { name: 'Link payment on 2026-03-02 to ACME DESIGN LLC' }));
    fireEvent.click(screen.getByRole('checkbox', { name: 'Link payment on 2026-04-10 to Acme Design' }));
    expect((screen.getByRole('button', { name: 'Link 2 payments' }) as HTMLButtonElement).disabled).toBe(false);

    fireEvent.change(screen.getByLabelText('Paid from for ACME DESIGN LLC'), { target: { value: 'card' } });
    fireEvent.click(screen.getByRole('button', { name: 'Link 2 payments' }));

    await waitFor(() => expect(calls.some((c) => c.url.includes('/vendors/v1/payments') && c.method === 'POST')).toBe(true));
    const post = calls.find((c) => c.url.includes('/vendors/v1/payments'));
    expect(post?.body).toEqual({
      payments: [
        { entryId: 'e1', paidBy: 'card' },
        { entryId: 'e2', paidBy: 'card' },
      ],
    });
    // The summary reloads after linking.
    await waitFor(() => expect(calls.filter((c) => c.url.includes('/vendors/1099')).length).toBeGreaterThan(1));
  });

  it('keeps the panel open with the error when linking fails, and Cancel closes it', async () => {
    installSummary((call) => {
      if (call.url.includes('/payment-suggestions')) {
        return json({ suggestions: [{ entryId: 'e1', date: '2026-03-02', memo: 'ACME DESIGN LLC', amount: 1200, paidBy: 'notKnown', reversed: false }] });
      }
      if (call.url.includes('/payments') && call.method === 'POST') return json({ error: 'The entry is already linked.' }, 400);
      return null;
    });
    await openSummary();
    await screen.findByText('Acme Design');

    const row = screen.getByText('Acme Design').closest('tr') as HTMLElement;
    fireEvent.click(within(row).getByRole('button', { name: 'Link payments' }));
    fireEvent.click(await screen.findByRole('checkbox', { name: 'Link payment on 2026-03-02 to ACME DESIGN LLC' }));
    fireEvent.click(screen.getByRole('button', { name: 'Link 1 payments' }));

    expect((await screen.findByRole('alert')).textContent).toContain('The entry is already linked.');
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(screen.queryByText('Link payments for Acme Design')).toBeNull();
  });

  it("opens a vendor's linked payments, corrects how paid with a PUT and unlinks with a DELETE", async () => {
    const calls = installSummary((call) => {
      if (call.url.includes('/vendors/v1/payments/e9') && call.method === 'PUT') return json({ entryId: 'e9', paidBy: 'card' });
      if (call.url.includes('/vendors/v1/payments/e9') && call.method === 'DELETE') return json({ unlinked: 'e9' });
      return null;
    });
    await openSummary();
    await screen.findByText('Acme Design');

    const row = screen.getByText('Acme Design').closest('tr') as HTMLElement;
    fireEvent.click(within(row).getByRole('button', { name: 'Linked payments' }));

    expect(await screen.findByText('Linked payments for Acme Design')).toBeTruthy();
    const picker = screen.getByLabelText('How paid for payment on 2026-02-01') as HTMLSelectElement;
    expect(picker.value).toBe('notKnown');
    fireEvent.change(picker, { target: { value: 'card' } });
    await waitFor(() => expect(calls.some((c) => c.url.includes('/vendors/v1/payments/e9') && c.method === 'PUT' && (c.body as { paidBy: string }).paidBy === 'card')).toBe(true));

    // After the change the summary reloads; open the panel again and unlink.
    await waitFor(() => expect(calls.filter((c) => c.url.includes('/vendors/1099')).length).toBeGreaterThan(1));
    const row2 = screen.getByText('Acme Design').closest('tr') as HTMLElement;
    fireEvent.click(within(row2).getByRole('button', { name: 'Linked payments' }));
    fireEvent.click(await screen.findByRole('button', { name: 'Unlink' }));
    await waitFor(() => expect(calls.some((c) => c.url.includes('/vendors/v1/payments/e9') && c.method === 'DELETE')).toBe(true));
  });
});

describe('W-9 date on the vendor list', () => {
  it('shows when each W-9 came in and marks the vendors with none', async () => {
    const row = { issue1099: true, taxIdType: 'ssn', taxIdLastFour: '6789', warning: null };
    const tax = { businessType: 'notKnown', paymentKind: 'services', isAttorney: false };
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      if (String(url).endsWith('/vault/status')) return json({ created: true, unlocked: true });
      return json({ vendors: [
        { ...row, id: '1', name: 'Sample Vendor A', tax: { ...tax, w9ReceivedOn: '2026-03-04' } },
        { ...row, id: '2', name: 'Sample Vendor B', tax: { ...tax, w9ReceivedOn: null } },
      ] });
    }));

    render(<VendorsScreen routes={[]} />);
    expect(await screen.findByRole('columnheader', { name: 'W-9 received' })).toBeTruthy();
    const line = (name: string) => screen.getByText(name).closest('tr')!.textContent;
    expect(line('Sample Vendor A')).toContain(appDate('2026-03-04'));
    expect(line('Sample Vendor B')).toContain('No date yet');
  });
});

describe('VendorsScreen tax ID error link', () => {
  it('ties the add form error to the tax ID input and the type select', async () => {
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      if (String(url).endsWith('/vault/status')) return json({ created: true, unlocked: true });
      return json({ vendors: [] });
    }));

    render(<VendorsScreen routes={[]} />);
    await screen.findByRole('heading', { name: 'Add a vendor' });
    fireEvent.change(screen.getByLabelText('Tax ID (full number or last four)'), { target: { value: secret } });
    fireEvent.click(screen.getByRole('button', { name: 'Add a vendor' }));

    const alert = await screen.findByRole('alert');
    expect(alert.id).toBe('vendor-add-error');
    const input = screen.getByLabelText('Tax ID (full number or last four)');
    expect(input.getAttribute('aria-describedby')).toBe('vendor-add-error');
    expect(input.getAttribute('aria-invalid')).toBe('true');
    expect(screen.getByLabelText('Tax ID type').getAttribute('aria-invalid')).toBe('true');
    expect(document.body.textContent).not.toContain(secret);
  });

  it('ties the edit form error to its tax ID input', async () => {
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      if (String(url).endsWith('/vault/status')) return json({ created: true, unlocked: true });
      return json({ vendors: [{ id: '1', name: 'Pat Example', issue1099: false, taxIdType: null, taxIdLastFour: null, tax: null, warning: null }] });
    }));

    render(<VendorsScreen routes={[]} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Edit' }));
    fireEvent.change(screen.getByLabelText('Tax ID (full number or last four)', { selector: '#vendor-edit-tax-id' }), { target: { value: secret } });
    fireEvent.click(screen.getByRole('button', { name: 'Save' }));

    const alert = await screen.findByRole('alert');
    expect(alert.id).toBe('vendor-edit-error');
    const input = screen.getByLabelText('Tax ID (full number or last four)', { selector: '#vendor-edit-tax-id' });
    expect(input.getAttribute('aria-describedby')).toBe('vendor-edit-error');
    expect(input.getAttribute('aria-invalid')).toBe('true');
  });
});

describe('VendorsScreen server tax ID error link', () => {
  it('ties a tax ID error returned by the server to the tax ID input', async () => {
    vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
      if (String(url).endsWith('/vault/status')) return json({ created: true, unlocked: true });
      if (String(url).endsWith('/vendors') && init?.method === 'POST') {
        return json({ error: 'A tax ID needs 9 digits.', field: 'taxId' }, 400);
      }
      return json({ vendors: [] });
    }));

    render(<VendorsScreen routes={[]} />);
    await screen.findByRole('heading', { name: 'Add a vendor' });
    fireEvent.change(screen.getByLabelText('Name'), { target: { value: 'Pat Example' } });
    fireEvent.change(screen.getByLabelText('Tax ID type'), { target: { value: 'ssn' } });
    fireEvent.change(screen.getByLabelText('Tax ID (full number or last four)'), { target: { value: '123-45-678' } });
    fireEvent.click(screen.getByRole('button', { name: 'Add a vendor' }));

    const alert = await screen.findByRole('alert');
    expect(alert.textContent).toBe('A tax ID needs 9 digits.');
    const input = screen.getByLabelText('Tax ID (full number or last four)');
    expect(input.getAttribute('aria-describedby')).toBe(alert.id);
    expect(document.getElementById(input.getAttribute('aria-describedby')!)?.textContent).toBe('A tax ID needs 9 digits.');
    expect(input.getAttribute('aria-invalid')).toBe('true');
    expect(document.body.textContent).not.toContain('123-45-678');
  });
});
