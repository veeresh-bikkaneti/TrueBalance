import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { Route } from '../../shared/route';
import { SortScreen } from './SortScreen';

const routes: Route[] = [
  { path: '/vault', label: 'Lock them', order: 20, section: 'setup', icon: () => null, component: () => null },
];

const account = { accountId: 'cccccccc-cccc-cccc-cccc-cccccccccccc', code: '5000', name: 'Rent', balance: 0, type: 'expense', isActive: true };
const bank = { accountId: 'dddddddd-dddd-dddd-dddd-dddddddddddd', code: '1000', name: 'Checking', balance: 10, type: 'asset', isActive: true, accountKind: 'bank' };
const office = { accountId: 'eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee', code: '6000', name: 'Supplies', balance: 0, type: 'expense', isActive: true };
const savings = { accountId: 'ffffffff-ffff-ffff-ffff-ffffffffffff', code: '1100', name: 'Savings', balance: 0, type: 'asset', isActive: true, accountKind: 'bank' };

/** A staged row on the checking account, with a suggested category. Fake data only. */
const stagedRow = (id: string, rowNumber: number, rowExtra: Record<string, unknown> = {}) => ({
  row: {
    id,
    rowNumber,
    date: '2026-01-05',
    description: 'Coffee',
    amount: -4.5,
    balance: null,
    status: 'pending',
    isExperimental: false,
    balanceCheckFailed: false,
    bankAccountId: bank.accountId,
    ...rowExtra,
  },
  suggestedCategoryAccountId: account.accountId,
});

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

afterEach(() => {
  vi.unstubAllGlobals();
  window.sessionStorage.clear();
});

interface Call {
  url: string;
  method: string;
  body: unknown;
}

function install(handler: (call: Call) => Response) {
  const calls: Call[] = [];
  const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
    const method = init?.method ?? 'GET';
    const body = init?.body ? JSON.parse(String(init.body)) as unknown : null;
    const call = { url, method, body };
    calls.push(call);
    return handler(call);
  });
  vi.stubGlobal('fetch', fetchMock);
  return calls;
}

describe('SortScreen', () => {
  // BG-209: the server keeps a discarded batch as Queued with a reset count. The list reads it as
  // thrown away instead of asking for work that was already discarded.
  it('reads a discarded batch as thrown away, not as not read yet', async () => {
    install((call) => {
      if (call.url === '/api/imports') {
        return json([
          { id: 'batch-1', extension: '.csv', status: 'queued', resetCount: 1, lastResetAtUtc: '2026-01-31T10:00:00Z' },
          { id: 'batch-2', extension: '.csv', status: 'queued', resetCount: 0 },
        ]);
      }
      if (call.url === '/api/books/settings') return json({ kinds: [], current: null, years: [] });
      if (call.url === '/api/vendors') return json([]);
      if (call.url === '/api/ledger/accounts') return json([bank]);
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);

    const buttons = await screen.findAllByRole('button', { name: 'Open CSV batch' });
    expect(buttons).toHaveLength(2);
    const text = buttons.map((button) => button.closest('li')?.textContent ?? '').join('|');
    expect(text).toContain('thrown away, nothing waiting');
    expect(text).toContain('not read yet');
  });

  it('asks for the same column and sign check on a PDF batch as on a CSV batch', async () => {
    install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.pdf', status: 'queued' }]);
      if (call.url === '/api/ledger/accounts') return json([bank]);
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open PDF batch' }));

    expect(screen.getByRole('button', { name: 'Preview the layout' })).toBeTruthy();
  });

  it('does not save a profile when the layout preview fails', async () => {
    const calls = install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 'queued' }]);
      if (call.url === '/api/ledger/accounts') return json([bank]);
      if (call.url === '/api/imports/batch-1/layout-preview') return json({ error: 'No statement rows were found.' }, 400);
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    fireEvent.change(screen.getByLabelText('Bank name'), { target: { value: 'Sample Bank' } });
    fireEvent.change(screen.getByLabelText('Bank account'), { target: { value: bank.accountId } });
    fireEvent.click(screen.getByRole('button', { name: 'Preview the layout' }));

    expect(await screen.findByRole('alert')).toBeTruthy();
    expect(screen.getByRole('alert').textContent).toContain('No statement rows were found.');
    expect((screen.getByRole('button', { name: 'Looks right, import it' }) as HTMLButtonElement).disabled).toBe(true);
    expect(calls.some((call) => call.method === 'PUT')).toBe(false);
    expect(calls.some((call) => call.url.endsWith('/import'))).toBe(false);
    expect(calls.find((call) => call.url.includes('layout-preview'))?.url).toBe('/api/imports/batch-1/layout-preview');
  });

  it('previews, then imports the batch with the right body, saving no profile', async () => {
    const calls = install((call) => {
      if (call.url === '/api/imports' && call.method === 'GET') return json([{ id: 'batch-1', extension: '.csv', status: 'queued' }]);
      if (call.url === '/api/ledger/accounts') return json([bank, account]);
      if (call.url === '/api/imports/batch-1/layout-preview') {
        return json({ layout: { amountLayout: 'signed', debitsCarryMinus: false }, balanceCheck: 'passed', balanceBacksIt: true, rows: [], balanceMeaning: 'available' });
      }
      if (call.url === '/api/imports/batch-1/import' && call.method === 'POST') return json({ rows: 1 });
      if (call.url === '/api/imports/batch-1/rows') {
        return json([{
          row: { id: 'row-1', rowNumber: 1, date: '2024-11-25', description: 'Coffee', amount: -4.5, balance: 10, status: 'pending', isExperimental: false, balanceCheckFailed: false },
          suggestedCategoryAccountId: account.accountId,
        }]);
      }
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    fireEvent.change(screen.getByLabelText('Bank name'), { target: { value: 'Sample Bank' } });
    fireEvent.change(screen.getByLabelText('Bank account'), { target: { value: bank.accountId } });
    fireEvent.click(screen.getByRole('button', { name: 'Preview the layout' }));
    await waitFor(() => expect((screen.getByRole('button', { name: 'Looks right, import it' }) as HTMLButtonElement).disabled).toBe(false));
    fireEvent.click(screen.getByRole('button', { name: 'Looks right, import it' }));

    await screen.findByText('Coffee');
    expect(calls.some((call) => call.method === 'PUT')).toBe(false);
    expect(calls.some((call) => call.url.includes('/imports/profiles'))).toBe(false);
    const imported = calls.find((call) => call.url === '/api/imports/batch-1/import');
    expect(imported?.body).toEqual({
      bankAccountId: bank.accountId,
      bankName: 'Sample Bank',
      layout: { amountLayout: 'signed', debitsCarryMinus: false },
    });
    const preview = calls.find((call) => call.url.includes('layout-preview'));
    expect(preview?.url).not.toContain('Sample');
  });

  it('imports with the sign the preview read, not the default control', async () => {
    const calls = install((call) => {
      if (call.url === '/api/imports' && call.method === 'GET') return json([{ id: 'batch-1', extension: '.csv', status: 'queued' }]);
      if (call.url === '/api/ledger/accounts') return json([bank, account]);
      if (call.url === '/api/imports/batch-1/layout-preview') {
        return json({ layout: { amountLayout: 'signedReversed', debitsCarryMinus: false }, balanceCheck: 'passed', balanceBacksIt: true, rows: [], balanceMeaning: 'available' });
      }
      if (call.url === '/api/imports/batch-1/import' && call.method === 'POST') return json({ rows: 0 });
      if (call.url === '/api/imports/batch-1/rows') return json([]);
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    fireEvent.change(screen.getByLabelText('Bank name'), { target: { value: 'Sample Bank' } });
    fireEvent.change(screen.getByLabelText('Bank account'), { target: { value: bank.accountId } });
    fireEvent.click(screen.getByRole('button', { name: 'Preview the layout' }));
    await waitFor(() => expect((screen.getByLabelText('Money out shows as') as HTMLSelectElement).value).toBe('plus'));
    fireEvent.click(screen.getByRole('button', { name: 'Looks right, import it' }));

    await waitFor(() => expect(calls.some((call) => call.url === '/api/imports/batch-1/import')).toBe(true));
    const imported = calls.find((call) => call.url === '/api/imports/batch-1/import');
    expect((imported?.body as { layout: unknown }).layout).toEqual({ amountLayout: 'signedReversed', debitsCarryMinus: false });
  });

  it('refuses to import when the balance column does not add up', async () => {
    install((call) => {
      if (call.url === '/api/imports' && call.method === 'GET') return json([{ id: 'batch-1', extension: '.csv', status: 'queued' }]);
      if (call.url === '/api/ledger/accounts') return json([bank, account]);
      if (call.url === '/api/imports/batch-1/layout-preview') {
        return json({ layout: { amountLayout: 'signed', debitsCarryMinus: false }, balanceCheck: 'failed', balanceBacksIt: false, rows: [], balanceMeaning: 'available' });
      }
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    fireEvent.change(screen.getByLabelText('Bank name'), { target: { value: 'Sample Bank' } });
    fireEvent.change(screen.getByLabelText('Bank account'), { target: { value: bank.accountId } });
    fireEvent.click(screen.getByRole('button', { name: 'Preview the layout' }));
    await screen.findByText(/balance column does not add up/);
    expect((screen.getByRole('button', { name: 'Looks right, import it' }) as HTMLButtonElement).disabled).toBe(true);
  });

  it('blocks a duplicate until Post anyway, then posts that override', async () => {
    const calls = install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 'staged' }]);
      if (call.url === '/api/ledger/accounts') return json([account, { ...account, accountId: 'bank-9', name: 'Everyday card' }]);
      if (call.url === '/api/imports/batch-1/rows') {
        return json([{
          row: { id: 'row-9', bankAccountId: 'bank-9', rowNumber: 2, date: '2024-11-26', description: 'Coffee', amount: -4.5, balance: null, status: 'duplicate', isExperimental: false, balanceCheckFailed: false },
          suggestedCategoryAccountId: account.accountId,
        }]);
      }
      if (call.url === '/api/imports/rows/row-9/post') return json({ id: 'entry-1' });
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    expect(await screen.findByText('Looks like a line from an earlier import')).toBeTruthy();
    const open = () => fireEvent.click(screen.getByRole('button', { name: 'Post anyway for row 2' }));
    open();
    const words = screen.getByRole('dialog').textContent ?? '';
    for (const word of ['4.50', 'Everyday card', account.name, 'will be counted twice']) expect(words).toContain(word);
    fireEvent.click(screen.getByRole('button', { name: 'Go back' }));
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(calls.some((call) => call.url.endsWith('/post'))).toBe(false);
    open();
    fireEvent.click(screen.getByRole('button', { name: 'Post it twice' }));

    await waitFor(() => expect(calls.some((call) => call.url === '/api/imports/rows/row-9/post')).toBe(true));
    expect(calls.find((call) => call.url.endsWith('/post'))?.body).toEqual({
      categoryAccountId: account.accountId,
      allowDuplicate: true,
      reviewed: false,
      vendorId: null,
    });
    expect(screen.getByText('Posted')).toBeTruthy();
  });

  it('shows a server error next to the post that failed', async () => {
    install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.ofx', status: 'staged' }]);
      if (call.url === '/api/ledger/accounts') return json([account]);
      if (call.url === '/api/imports/batch-1/rows') {
        return json([{
          row: { id: 'row-1', rowNumber: 1, date: '2024-11-25', description: 'Coffee', amount: 8, balance: 8, status: 'pending', isExperimental: false, balanceCheckFailed: false },
          suggestedCategoryAccountId: account.accountId,
        }]);
      }
      if (call.url.endsWith('/post')) return json({ error: 'The category does not exist.' }, 400);
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open OFX batch' }));
    fireEvent.click(await screen.findByRole('button', { name: 'Post row 1' }));
    expect((await screen.findByRole('alert')).textContent).toContain('The category does not exist.');
  });

  it('asks before discard, and hides discard once a row is posted', async () => {
    const calls = install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 'staged' }]);
      if (call.url === '/api/ledger/accounts') return json([account]);
      if (call.url === '/api/imports/batch-1/rows') {
        return json([{
          row: { id: 'row-1', rowNumber: 1, date: '2024-11-25', description: 'Coffee', amount: -1, balance: 1, status: 'pending', isExperimental: false, balanceCheckFailed: false },
          suggestedCategoryAccountId: null,
        }]);
      }
      if (call.url === '/api/imports/batch-1/discard') return json({ discarded: 1 });
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    fireEvent.click(await screen.findByRole('button', { name: 'Discard this batch' }));
    expect(screen.getByText(/Discard this batch\?/)).toBeTruthy();
    expect(calls.some((call) => call.url.endsWith('/discard'))).toBe(false);
    fireEvent.click(screen.getByRole('button', { name: 'Discard the batch' }));
    await waitFor(() => expect(calls.some((call) => call.method === 'POST' && call.url === '/api/imports/batch-1/discard')).toBe(true));
  });


  it('suggests a vendor only on a whole-word name match, hides the picker on money in, and posts the picked vendorId', async () => {
    const calls = install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 'staged' }]);
      if (call.url === '/api/ledger/accounts') return json([account]);
      if (call.url === '/api/vendors') {
        return json({ vendors: [{ id: 'v1', name: 'Acme Design', issue1099: true, taxIdType: null, taxIdLastFour: null }] });
      }
      if (call.url === '/api/imports/batch-1/rows') {
        return json([
          { row: { id: 'row-1', rowNumber: 1, date: '2026-01-05', description: 'ACME DESIGN LLC', amount: -1200, balance: null, status: 'pending', isExperimental: false, balanceCheckFailed: false }, suggestedCategoryAccountId: account.accountId },
          { row: { id: 'row-2', rowNumber: 2, date: '2026-01-06', description: 'Coffee shop', amount: -4.5, balance: null, status: 'pending', isExperimental: false, balanceCheckFailed: false }, suggestedCategoryAccountId: account.accountId },
          { row: { id: 'row-3', rowNumber: 3, date: '2026-01-07', description: 'Client refund', amount: 500, balance: null, status: 'pending', isExperimental: false, balanceCheckFailed: false }, suggestedCategoryAccountId: account.accountId },
        ]);
      }
      if (call.url.endsWith('/post')) return json({ id: 'entry-1' });
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));

    // A suggestion is pre-selected only when the payee text matches a vendor name, whole words.
    const row1Vendor = (await screen.findByLabelText('Vendor for row 1')) as HTMLSelectElement;
    expect(row1Vendor.value).toBe('v1');
    expect((screen.getByLabelText('Vendor for row 2') as HTMLSelectElement).value).toBe('');

    // Money-in rows have no picker at all.
    expect(screen.queryByLabelText('Vendor for row 3')).toBeNull();
    expect(screen.getByText('Money in, no vendor')).toBeTruthy();

    expect(screen.getByText(/If a line paid a contractor, pick the vendor too/)).toBeTruthy();

    // Pick a vendor on row 2 and post it: the vendorId goes with the post.
    fireEvent.change(screen.getByLabelText('Vendor for row 2'), { target: { value: 'v1' } });
    fireEvent.click(screen.getByRole('button', { name: 'Post row 2' }));
    await waitFor(() => expect(calls.some((c) => c.url === '/api/imports/rows/row-2/post')).toBe(true));
    expect(calls.find((c) => c.url.endsWith('row-2/post'))?.body).toEqual({
      categoryAccountId: account.accountId,
      allowDuplicate: false,
      reviewed: false,
      vendorId: 'v1',
    });

    // Row 1 posts with its suggested vendor; the money-in row posts with none.
    fireEvent.click(screen.getByRole('button', { name: 'Post row 1' }));
    await waitFor(() => expect(calls.some((c) => c.url === '/api/imports/rows/row-1/post')).toBe(true));
    expect(calls.find((c) => c.url.endsWith('row-1/post'))?.body).toMatchObject({ vendorId: 'v1' });

    fireEvent.click(screen.getByRole('button', { name: 'Post row 3' }));
    await waitFor(() => expect(calls.some((c) => c.url === '/api/imports/rows/row-3/post')).toBe(true));
    expect(calls.find((c) => c.url.endsWith('row-3/post'))?.body).toMatchObject({ vendorId: null });
  });

  it('hides discard when a row is already posted', async () => {
    install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 'staged' }]);
      if (call.url === '/api/ledger/accounts') return json([account]);
      if (call.url === '/api/imports/batch-1/rows') {
        return json([{
          row: { id: 'row-1', rowNumber: 1, date: '2024-11-25', description: 'Coffee', amount: -1, balance: 1, status: 'posted', isExperimental: false, balanceCheckFailed: false },
          suggestedCategoryAccountId: account.accountId,
        }]);
      }
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    expect(await screen.findByText('Posted')).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'Discard this batch' })).toBeNull();
  });

  it('matches a row to the entry already in the books, then shows Posted', async () => {
    const calls = install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 'staged' }]);
      if (call.url === '/api/ledger/accounts') return json([bank, account]);
      if (call.url === '/api/imports/batch-1/rows') {
        return json([{ ...stagedRow('row-1', 1, { amount: -50, description: 'Transfer out' }), suggestedCategoryAccountId: null, bookedEntryId: 'entry-7' }]);
      }
      if (call.url === '/api/imports/rows/row-1/match') return json({ matched: true });
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    fireEvent.click(await screen.findByRole('button', { name: 'Match row 1' }));

    await waitFor(() => expect(calls.some((call) => call.url === '/api/imports/rows/row-1/match')).toBe(true));
    const match = calls.find((call) => call.url === '/api/imports/rows/row-1/match');
    expect(match?.method).toBe('POST');
    expect(match?.body).toEqual({ entryId: 'entry-7' });
    expect(await screen.findByText('Posted')).toBeTruthy();
  });

  it('splits one row across categories and posts only when the lines add up to the row', async () => {
    const calls = install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 'staged' }]);
      if (call.url === '/api/ledger/accounts') return json([bank, account, office]);
      if (call.url === '/api/imports/batch-1/rows') {
        return json([{ ...stagedRow('row-1', 1, { amount: -10, description: 'Hardware store' }), suggestedCategoryAccountId: null }]);
      }
      if (call.url === '/api/imports/rows/row-1/post') return json({ id: 'entry-1' });
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    fireEvent.click(await screen.findByRole('button', { name: 'Split row 1' }));
    fireEvent.change(screen.getByLabelText('Split line 1 category for row 1'), { target: { value: account.accountId } });
    fireEvent.change(screen.getByLabelText('Split line 1 amount for row 1'), { target: { value: '4' } });
    expect(screen.getByText('Left to split: 6.00')).toBeTruthy();
    expect((screen.getByRole('button', { name: 'Post row 1' }) as HTMLButtonElement).disabled).toBe(true);

    fireEvent.click(screen.getByRole('button', { name: 'Add a split line' }));
    fireEvent.change(screen.getByLabelText('Split line 2 category for row 1'), { target: { value: office.accountId } });
    fireEvent.change(screen.getByLabelText('Split line 2 amount for row 1'), { target: { value: '6' } });
    expect(screen.getByText('Left to split: 0.00')).toBeTruthy();
    const post = screen.getByRole('button', { name: 'Post row 1' }) as HTMLButtonElement;
    expect(post.disabled).toBe(false);
    fireEvent.click(post);

    await waitFor(() => expect(calls.some((call) => call.url === '/api/imports/rows/row-1/post')).toBe(true));
    expect(calls.find((call) => call.url === '/api/imports/rows/row-1/post')?.body).toEqual({
      categoryAccountId: account.accountId,
      allowDuplicate: false,
      reviewed: false,
      vendorId: null,
      splitLines: [
        { categoryAccountId: account.accountId, amount: 4 },
        { categoryAccountId: office.accountId, amount: 6 },
      ],
    });
  });

  // TD-041: a 108.00 deposit is 100.00 of sales and 8.00 of tax owed (a liability account).
  it('splits a deposit between income and sales tax payable', async () => {
    const income = { accountId: '11111111-1111-1111-1111-111111111111', code: '4000', name: 'Business Income', balance: 0, type: 'revenue', isActive: true, accountKind: null };
    const tax = { accountId: '22222222-2222-2222-2222-222222222222', code: '2260', name: 'Sales Tax Payable', balance: 0, type: 'liability', isActive: true, accountKind: 'salesTaxPayable' };
    const calls = install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 'staged' }]);
      if (call.url === '/api/ledger/accounts') return json([bank, income, tax]);
      if (call.url === '/api/imports/batch-1/rows') {
        return json([{ ...stagedRow('row-1', 1, { amount: 108, description: 'Sample sale' }), suggestedCategoryAccountId: null }]);
      }
      if (call.url === '/api/imports/rows/row-1/post') return json({ id: 'entry-1' });
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    fireEvent.click(await screen.findByRole('button', { name: 'Split row 1' }));
    fireEvent.change(screen.getByLabelText('Split line 1 category for row 1'), { target: { value: income.accountId } });
    fireEvent.change(screen.getByLabelText('Split line 1 amount for row 1'), { target: { value: '100' } });
    fireEvent.click(screen.getByRole('button', { name: 'Add a split line' }));
    fireEvent.change(screen.getByLabelText('Split line 2 category for row 1'), { target: { value: tax.accountId } });
    fireEvent.change(screen.getByLabelText('Split line 2 amount for row 1'), { target: { value: '8' } });
    fireEvent.click(screen.getByRole('button', { name: 'Post row 1' }));

    await waitFor(() => expect(calls.some((call) => call.url === '/api/imports/rows/row-1/post')).toBe(true));
    expect((calls.find((call) => call.url === '/api/imports/rows/row-1/post')?.body as { splitLines: unknown }).splitLines).toEqual([
      { categoryAccountId: income.accountId, amount: 100 },
      { categoryAccountId: tax.accountId, amount: 8 },
    ]);
  });

  it('unmatches a suggested transfer pair, then reloads the rows', async () => {
    let rowLoads = 0;
    const calls = install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 'staged' }]);
      if (call.url === '/api/ledger/accounts') return json([bank, savings]);
      if (call.url === '/api/imports/batch-1/rows') {
        rowLoads += 1;
        return json([
          { ...stagedRow('row-1', 1, { amount: -200, description: 'To savings' }), suggestedCategoryAccountId: null, pairRowId: 'row-2', pairAccountId: savings.accountId },
          { ...stagedRow('row-2', 2, { amount: 200, description: 'From checking' }), suggestedCategoryAccountId: null, pairRowId: 'row-1', pairAccountId: bank.accountId },
        ]);
      }
      if (call.url === '/api/imports/rows/row-1/unmatch') return json({ unmatched: true });
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    expect(await screen.findByText(/Matched with row 2, From checking/)).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: 'Unmatch row 1' }));

    await waitFor(() => expect(rowLoads).toBe(2));
    const unmatch = calls.find((call) => call.url === '/api/imports/rows/row-1/unmatch');
    expect(unmatch?.method).toBe('POST');
    expect(unmatch?.body).toEqual({ otherRowId: 'row-2' });
  });
});

describe('Post all', () => {
  it('posts only the plain lines, says what is left, and estimates from the register', async () => {
    const calls = install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 'staged' }]);
      if (call.url === '/api/ledger/accounts') return json([bank, account]);
      if (call.url === '/api/imports/batch-1/rows') return json([stagedRow('r1', 1), stagedRow('r2', 2, { status: 'duplicate' })]);
      if (call.url === `/api/ledger/accounts/${bank.accountId}/register?from=2026-01-05`) return json({ openingBalance: 100, rows: [] });
      if (call.method === 'POST') return json({ ok: true });
      return json({ vendors: [] });
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    // The duplicate adds no money: 100 - 4.50 on both lines.
    await waitFor(() => expect(screen.getAllByText('95.50')).toHaveLength(2));
    fireEvent.click(screen.getByRole('button', { name: 'Post all ready (1)' }));
    expect(screen.getByText(/Post 1 line: money out 4.50, money in 0.00/)).toBeTruthy();
    expect(calls.filter((c) => c.method === 'POST')).toHaveLength(0);
    fireEvent.click(screen.getByRole('button', { name: 'Yes, post them' }));

    expect(await screen.findByText('Posted 1. 1 still needs you.')).toBeTruthy();
    expect(calls.filter((c) => c.method === 'POST')).toHaveLength(1);
  });

  it('applies the bulk category to money-out lines only, and Cancel posts nothing', async () => {
    const calls = install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 'staged' }]);
      if (call.url === '/api/ledger/accounts') return json([bank, account]);
      if (call.url === '/api/imports/batch-1/rows') {
        return json([
          { row: { id: 'out-1', rowNumber: 1, date: '2026-01-05', description: 'Coffee shop', amount: -4.5, balance: null, status: 'pending', isExperimental: false, balanceCheckFailed: false }, suggestedCategoryAccountId: null },
          { row: { id: 'in-1', rowNumber: 2, date: '2026-01-06', description: 'Client refund', amount: 500, balance: null, status: 'pending', isExperimental: false, balanceCheckFailed: false }, suggestedCategoryAccountId: null },
        ]);
      }
      if (call.method === 'POST') return json({ ok: true });
      return json({ vendors: [] });
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    fireEvent.change(await screen.findByLabelText('Category for every money-out line without one'), { target: { value: account.accountId } });
    fireEvent.click(screen.getByRole('button', { name: 'Apply' }));
    expect(await screen.findByRole('button', { name: 'Post all ready (1)' })).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: 'Post all ready (1)' }));
    expect(screen.getByText(/money in 0.00/)).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(screen.queryByRole('group', { name: 'Confirm post all' })).toBeNull();
    expect(calls.filter((c) => c.method === 'POST')).toHaveLength(0);
  });
  it('shows the layout and the preview direction in words, never as raw code names', async () => {
    install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 'queued' }]);
      if (call.url === '/api/ledger/accounts') return json([bank, account]);
      if (call.url === '/api/imports/batch-1/layout-preview') {
        return json({
          layout: { amountLayout: 'signedReversed', debitsCarryMinus: false },
          balanceCheck: 'passed',
          balanceBacksIt: true,
          rows: [{ date: '2026-01-05', description: 'Coffee', direction: 'MoneyOut', amount: 4.5 }],
          balanceMeaning: 'available',
        });
      }
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    fireEvent.change(screen.getByLabelText('Bank name'), { target: { value: 'Sample Bank' } });
    fireEvent.change(screen.getByLabelText('Bank account'), { target: { value: bank.accountId } });
    fireEvent.click(screen.getByRole('button', { name: 'Preview the layout' }));

    const preview = await screen.findByRole('list', { name: 'Layout preview' });
    expect(within(preview).getByText(/Jan 5 2026 Coffee money out 4.50/)).toBeTruthy();

    // No code name reaches a person: not the layout, not the direction, not a trip log tag.
    const shown = document.body.textContent ?? '';
    for (const token of ['signedReversed', 'debitCredit', 'trip-log', 'MoneyOut', 'MoneyIn', 'signed']) {
      expect(shown).not.toContain(token);
    }
  });
});

describe('the empty sort screen', () => {
  // BG-128: Home said two papers waited while this screen said nothing was waiting and named the wrong step.
  it('names the paper inbox as the step that fills the list', async () => {
    install((call) => {
      if (call.url === '/api/imports') return json([]);
      if (call.url === '/api/ledger/accounts') return json([]);
      return json({ error: 'unexpected' }, 500);
    });

    const withInbox: Route[] = [
      ...routes,
      { path: '/papers', label: 'Paper inbox', order: 25, section: 'main', icon: () => null, component: () => null },
    ];
    render(<SortScreen routes={withInbox} />);

    const link = await screen.findByRole('link', { name: 'Paper inbox' });
    expect(link.getAttribute('href')).toBe('#/papers');
    expect(screen.getByText(/once you check it and press Add/)).toBeTruthy();
    expect(screen.queryByText(/Bring your papers in on step 3/)).toBeNull();
  });
});

describe('BG-165 Post all ready with the real wire shape', () => {
  // The rows route answers canPost from the split gate, which is false for every
  // plain row (no split lines to add up). Post all must still enable once each
  // plain row has a category.
  it('enables Post all ready for plain rows the server marks canPost false', async () => {
    install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 'staged' }]);
      if (call.url === '/api/ledger/accounts') return json([bank, account]);
      if (call.url === '/api/imports/batch-1/rows') {
        return json([
          { ...stagedRow('r1', 1), canPost: false },
          { ...stagedRow('r2', 2, { description: 'Client payment', amount: 200 }), canPost: false },
        ]);
      }
      if (call.method === 'POST') return json({ ok: true });
      return json({ vendors: [] });
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));

    const button = (await screen.findByRole('button', { name: 'Post all ready (2)' })) as HTMLButtonElement;
    expect(button.disabled).toBe(false);
  });

  it('still keeps a row with server split lines that do not add up out of Post all', async () => {
    install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 'staged' }]);
      if (call.url === '/api/ledger/accounts') return json([bank, account]);
      if (call.url === '/api/imports/batch-1/rows') {
        return json([
          { ...stagedRow('r1', 1), canPost: false },
          {
            ...stagedRow('r2', 2),
            canPost: false,
            splitLines: [{ categoryAccountId: account.accountId, amount: 1 }],
          },
        ]);
      }
      if (call.method === 'POST') return json({ ok: true });
      return json({ vendors: [] });
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));

    expect(await screen.findByRole('button', { name: 'Post all ready (1)' })).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'Post all ready (2)' })).toBeNull();
  });
});

describe('BG-166 category picks survive navigation', () => {
  it('keeps a picked category when the screen unmounts and remounts', async () => {
    install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 'staged' }]);
      if (call.url === '/api/ledger/accounts') return json([bank, account, office]);
      if (call.url === '/api/imports/batch-1/rows') {
        return json([{ ...stagedRow('r1', 1), suggestedCategoryAccountId: null }]);
      }
      return json({ vendors: [] });
    });

    const first = render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    const select = (await screen.findByLabelText('Category for row 1')) as HTMLSelectElement;
    expect(select.value).toBe('');
    fireEvent.change(select, { target: { value: office.accountId } });
    expect((screen.getByLabelText('Category for row 1') as HTMLSelectElement).value).toBe(office.accountId);
    first.unmount();

    // Navigating away and back remounts the screen; the pick must still be there.
    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    const again = (await screen.findByLabelText('Category for row 1')) as HTMLSelectElement;
    expect(again.value).toBe(office.accountId);
  });

  it('keeps a picked category when the rows reload (a suggestion never overrides a pick)', async () => {
    let rowLoads = 0;
    install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 'staged' }]);
      if (call.url === '/api/ledger/accounts') return json([bank, account, office, savings]);
      if (call.url === '/api/imports/batch-1/rows') {
        rowLoads += 1;
        return json([
          { ...stagedRow('r1', 1, { amount: -200, description: 'To savings' }), suggestedCategoryAccountId: null, pairRowId: 'r2', pairAccountId: savings.accountId },
          { ...stagedRow('r2', 2, { amount: 200, description: 'From checking' }), suggestedCategoryAccountId: account.accountId, pairRowId: 'r1', pairAccountId: bank.accountId },
        ]);
      }
      if (call.url === '/api/imports/rows/r1/unmatch') return json({ unmatched: true });
      return json({ vendors: [] });
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    // Row 2 carries a server suggestion; the person overrides it with their own pick.
    const select = (await screen.findByLabelText('Category for row 2')) as HTMLSelectElement;
    fireEvent.change(select, { target: { value: office.accountId } });

    // Unmatching row 1 reloads the rows; the pick on row 2 must survive the reload.
    fireEvent.click(screen.getByRole('button', { name: 'Unmatch row 1' }));
    await waitFor(() => expect(rowLoads).toBe(2));
    expect((screen.getByLabelText('Category for row 2') as HTMLSelectElement).value).toBe(office.accountId);
  });
});

describe('BG-167 matched transfer rows keep a Post button', () => {
  it('posts a paired row against the other side account', async () => {
    const calls = install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 'staged' }]);
      if (call.url === '/api/ledger/accounts') return json([bank, savings]);
      if (call.url === '/api/imports/batch-1/rows') {
        return json([
          { ...stagedRow('r1', 1, { amount: -200, description: 'To savings' }), suggestedCategoryAccountId: null, pairRowId: 'r2', pairAccountId: savings.accountId },
          { ...stagedRow('r2', 2, { amount: 200, description: 'From checking' }), suggestedCategoryAccountId: null, pairRowId: 'r1', pairAccountId: bank.accountId },
        ]);
      }
      if (call.url === '/api/imports/rows/r1/post') return json({ id: 'entry-1' });
      return json({ vendors: [] });
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    expect(await screen.findByText(/Matched with row 2, From checking/)).toBeTruthy();

    const post = screen.getByRole('button', { name: 'Post row 1' }) as HTMLButtonElement;
    expect(post.disabled).toBe(false);
    fireEvent.click(post);

    await waitFor(() => expect(calls.some((call) => call.url === '/api/imports/rows/r1/post')).toBe(true));
    const body = calls.find((call) => call.url === '/api/imports/rows/r1/post')?.body as { categoryAccountId: string };
    expect(body.categoryAccountId).toBe(savings.accountId);
  });
});

describe('BG-181 long memo wraps', () => {
  // Vitest replaces CSS imports with an empty module, so the stylesheet is read
  // from disk the same way contrast.test.ts reads theme.css.
  type NodeFileSystem = { readFileSync: (path: string, encoding: 'utf8') => string };
  type NodeRuntime = { cwd: () => string; getBuiltinModule: (id: string) => unknown };

  const nodeRuntime = (globalThis as unknown as { process?: NodeRuntime }).process;

  function readStylesheet(relativePath: string): string {
    const fileSystem = nodeRuntime?.getBuiltinModule('node:fs') as NodeFileSystem | undefined;
    const root = nodeRuntime?.cwd();
    if (fileSystem === undefined || root === undefined) {
      throw new Error('stylesheets are read from disk, so these tests need Node through Vitest');
    }
    return fileSystem.readFileSync(`${root}/${relativePath}`, 'utf8');
  }

  it('gives the description cell a wrap rule so a long memo cannot overflow the table', async () => {
    install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 'staged' }]);
      if (call.url === '/api/ledger/accounts') return json([bank, account]);
      if (call.url === '/api/imports/batch-1/rows') {
        return json([{ ...stagedRow('r1', 1, { description: 'A'.repeat(200) }), suggestedCategoryAccountId: null }]);
      }
      return json({ vendors: [] });
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    const memo = await screen.findByText('A'.repeat(200));
    const cell = memo.closest('td');
    expect(cell?.className).toContain('imports-desc');

    const css = readStylesheet('src/features/imports/imports.css');
    const rule = new RegExp(`\\.imports-desc[^{}]*\\{([^}]*)\\}`).exec(css);
    expect(rule, 'imports.css has no .imports-desc rule').not.toBeNull();
    expect(rule?.[1]).toMatch(/overflow-wrap|word-wrap|word-break/);
  });
});

describe('BG-192 two batches read apart', () => {
  it('labels each batch with its own source file name', async () => {
    install((call) => {
      if (call.url === '/api/imports') {
        return json([
          { id: 'batch-1', extension: '.csv', status: 'staged', createdAtUtc: '2026-01-15T10:00:00Z', sourceName: 'january-checking.csv' },
          { id: 'batch-2', extension: '.csv', status: 'staged', createdAtUtc: '2026-01-15T11:00:00Z', sourceName: 'january-savings.csv' },
        ]);
      }
      if (call.url === '/api/ledger/accounts') return json([bank]);
      return json({ vendors: [] });
    });

    render(<SortScreen routes={routes} />);

    expect(await screen.findByText(/january-checking\.csv/)).toBeTruthy();
    expect(await screen.findByText(/january-savings\.csv/)).toBeTruthy();
  });
});

describe('BG-166 category picks survive refetch with real GUID row ids', () => {
  it('keeps picks on 3 rows when the rows reload with the real wire shape', async () => {
    // Real wire shape: GUID row ids, camelCase enum status, GUID account ids.
    const rowId1 = 'a1b2c3d4-e5f6-7890-abcd-ef1234567890';
    const rowId2 = 'b2c3d4e5-f6a7-8901-bcde-f12345678901';
    const rowId3 = 'c3d4e5f6-a7b8-9012-cdef-123456789012';
    let rowLoads = 0;
    install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 'staged' }]);
      if (call.url === '/api/ledger/accounts') return json([bank, account, office]);
      if (call.url === '/api/imports/batch-1/rows') {
        rowLoads += 1;
        return json([
          { row: { id: rowId1, rowNumber: 1, date: '2026-01-05', description: 'Coffee', amount: -4.5, balance: null, status: 'pending', isExperimental: false, balanceCheckFailed: false, bankAccountId: bank.accountId }, suggestedCategoryAccountId: null },
          { row: { id: rowId2, rowNumber: 2, date: '2026-01-06', description: 'Lunch', amount: -12.0, balance: null, status: 'pending', isExperimental: false, balanceCheckFailed: false, bankAccountId: bank.accountId }, suggestedCategoryAccountId: null },
          { row: { id: rowId3, rowNumber: 3, date: '2026-01-07', description: 'Supplies', amount: -30.0, balance: null, status: 'pending', isExperimental: false, balanceCheckFailed: false, bankAccountId: bank.accountId }, suggestedCategoryAccountId: account.accountId },
        ]);
      }
      if (call.url.startsWith('/api/ledger/accounts/') && call.url.includes('/register')) return json({ openingBalance: 0 });
      return json({ vendors: [] });
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));

    // Pick categories on all 3 rows.
    fireEvent.change(await screen.findByLabelText('Category for row 1'), { target: { value: office.accountId } });
    fireEvent.change(screen.getByLabelText('Category for row 2'), { target: { value: account.accountId } });
    fireEvent.change(screen.getByLabelText('Category for row 3'), { target: { value: office.accountId } });

    // Trigger the refetch the real screen does: re-open the same batch.
    fireEvent.click(screen.getByRole('button', { name: 'Open CSV batch' }));
    await waitFor(() => expect(rowLoads).toBe(2));

    // All 3 picks remain, keyed by stable GUID row id.
    expect((screen.getByLabelText('Category for row 1') as HTMLSelectElement).value).toBe(office.accountId);
    expect((screen.getByLabelText('Category for row 2') as HTMLSelectElement).value).toBe(account.accountId);
    expect((screen.getByLabelText('Category for row 3') as HTMLSelectElement).value).toBe(office.accountId);
  });
});

// BG-196 (R-155): a long cell stretches the sort table the same way it stretches the paper
// preview. The description is covered by BG-181; the vendor name shown on a posted row is not.
describe('BG-196 a long vendor name wraps', () => {
  type NodeFileSystem = { readFileSync: (path: string, encoding: 'utf8') => string };
  type NodeRuntime = { cwd: () => string; getBuiltinModule: (id: string) => unknown };
  const nodeRuntime = (globalThis as unknown as { process?: NodeRuntime }).process;

  function readStylesheet(relativePath: string): string {
    const fileSystem = nodeRuntime?.getBuiltinModule('node:fs') as NodeFileSystem | undefined;
    const root = nodeRuntime?.cwd();
    if (fileSystem === undefined || root === undefined) {
      throw new Error('stylesheets are read from disk, so these tests need Node through Vitest');
    }
    return fileSystem.readFileSync(`${root}/${relativePath}`, 'utf8');
  }

  it('gives the vendor cell a wrap rule so a long name cannot stretch the row', async () => {
    const vendorName = 'Northern Lights Bookkeeping and Advisory Collective';
    install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 'staged' }]);
      if (call.url === '/api/ledger/accounts') return json([account]);
      if (call.url === '/api/vendors') {
        return json({ vendors: [{ id: 'v1', name: vendorName, issue1099: false, taxIdType: null, taxIdLastFour: null }] });
      }
      if (call.url === '/api/imports/batch-1/rows') {
        return json([{ ...stagedRow('r1', 1, { description: vendorName, status: 'posted' }), suggestedCategoryAccountId: account.accountId }]);
      }
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));

    // The name shows up in the description cell too (that is how the suggestion matched it),
    // so every cell that holds it must wrap.
    const cells = (await screen.findAllByText(vendorName)).map((node) => node.closest('td'));
    expect(cells.length).toBeGreaterThan(1);
    const classes = cells.map((td) => td?.className ?? '');
    expect(classes.every((name) => name.includes('imports-text')), classes.join(' | ')).toBe(true);

    const css = readStylesheet('src/features/imports/imports.css');
    const rule = new RegExp(String.raw`\.imports-text[^{}]*\{([^}]*)\}`).exec(css);
    expect(rule, 'imports.css has no .imports-text rule').not.toBeNull();
    expect(rule?.[1]).toMatch(/overflow-wrap|word-wrap|word-break/);
  });
});

// BG-202: a statement row dated in another year posts into that year's books, so the row names
// the year before Post, the same way the journal entry form does (BG-183).
describe('BG-202 a prior-year row names the year it posts to', () => {
  it('shows This posts to 2025 on a 2025 row and nothing on a 2026 row', async () => {
    install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 'staged' }]);
      if (call.url === '/api/ledger/accounts') return json([bank, account]);
      if (call.url === '/api/books/settings') return json({ kinds: [], current: { kind: 'sole-proprietor', taxYear: 2026 } });
      if (call.url === '/api/imports/batch-1/rows') {
        return json([
          stagedRow('r1', 1, { date: '2025-12-20' }),
          stagedRow('r2', 2, { date: '2026-01-05' }),
        ]);
      }
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));

    const flag = await screen.findByText('This posts to 2025');
    expect(flag.closest('tr')?.textContent).toContain('Dec 20 2025');
    // The 2026 row posts where the books are, so it says nothing.
    expect(screen.queryByText('This posts to 2026')).toBeNull();
  });
});

// BG-225: a single Amount column whose values carry no minus sign reads as one direction for
// every row, so an expense can import as money in silently. The screen warns, offers three
// direction choices with none pre-picked, and keeps the import disabled until one is picked.
describe('BG-225 an unsigned Amount column asks for the direction', () => {
  const openLayoutForm = async () => {
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    fireEvent.change(screen.getByLabelText('Bank name'), { target: { value: 'Sample Bank' } });
    fireEvent.change(screen.getByLabelText('Bank account'), { target: { value: bank.accountId } });
  };

  const installLayout = (rows: unknown[], amountLayout = 'signed') => install((call) => {
    if (call.url === '/api/imports' && call.method === 'GET') return json([{ id: 'batch-1', extension: '.csv', status: 'queued' }]);
    if (call.url === '/api/ledger/accounts') return json([bank, account]);
    if (call.url === '/api/imports/batch-1/layout-preview') {
      return json({
        layout: { amountLayout, debitsCarryMinus: false },
        balanceCheck: 'passed',
        balanceBacksIt: true,
        rows,
        balanceMeaning: 'available',
      });
    }
    if (call.url === '/api/imports/batch-1/import' && call.method === 'POST') return json({ rows: rows.length });
    if (call.url === '/api/imports/batch-1/rows') return json([]);
    return json({ error: 'unexpected' }, 500);
  });

  const importButton = () => screen.getByRole('button', { name: 'Looks right, import it' }) as HTMLButtonElement;

  it('warns when every row is positive, pre-picks nothing, and imports only after a pick', async () => {
    const calls = installLayout([
      { date: '2026-01-05', description: 'Coffee', direction: 'MoneyIn', amount: 4.5 },
      { date: '2026-01-06', description: 'Lunch', direction: 'MoneyIn', amount: 12 },
    ]);

    render(<SortScreen routes={routes} />);
    await openLayoutForm();
    fireEvent.click(screen.getByRole('button', { name: 'Preview the layout' }));

    const warning = await screen.findByRole('group', { name: 'Amount direction' });
    const out = within(warning).getByRole('radio', { name: 'All money out' }) as HTMLInputElement;
    const into = within(warning).getByRole('radio', { name: 'All money in' }) as HTMLInputElement;
    const kept = within(warning).getByRole('radio', { name: 'The signs are correct' }) as HTMLInputElement;
    // None of the three comes pre-picked.
    expect(out.checked).toBe(false);
    expect(into.checked).toBe(false);
    expect(kept.checked).toBe(false);

    // The import stays disabled until one is picked.
    expect(importButton().disabled).toBe(true);

    fireEvent.click(out);
    expect(out.checked).toBe(true);
    // The pick drives the same money-out control the import body is built from.
    expect((screen.getByLabelText('Money out shows as') as HTMLSelectElement).value).toBe('plus');
    await waitFor(() => expect(importButton().disabled).toBe(false));

    fireEvent.click(importButton());
    await waitFor(() => expect(calls.some((call) => call.url === '/api/imports/batch-1/import')).toBe(true));
    const imported = calls.find((call) => call.url === '/api/imports/batch-1/import');
    expect((imported?.body as { layout: unknown }).layout).toEqual({ amountLayout: 'signedReversed', debitsCarryMinus: false });
  });

  it('maps All money in to the signed layout sent to the backend', async () => {
    const calls = installLayout([
      { date: '2026-01-05', description: 'Coffee', direction: 'MoneyIn', amount: 4.5 },
      { date: '2026-01-06', description: 'Lunch', direction: 'MoneyIn', amount: 12 },
    ]);

    render(<SortScreen routes={routes} />);
    await openLayoutForm();
    fireEvent.click(screen.getByRole('button', { name: 'Preview the layout' }));

    const warning = await screen.findByRole('group', { name: 'Amount direction' });
    fireEvent.click(within(warning).getByRole('radio', { name: 'All money in' }));
    expect((screen.getByLabelText('Money out shows as') as HTMLSelectElement).value).toBe('minus');

    await waitFor(() => expect(importButton().disabled).toBe(false));
    fireEvent.click(importButton());
    await waitFor(() => expect(calls.some((call) => call.url === '/api/imports/batch-1/import')).toBe(true));
    const imported = calls.find((call) => call.url === '/api/imports/batch-1/import');
    expect((imported?.body as { layout: unknown }).layout).toEqual({ amountLayout: 'signed', debitsCarryMinus: false });
  });

  it('maps The signs are correct to the layout the preview read', async () => {
    const calls = installLayout([
      { date: '2026-01-05', description: 'Coffee', direction: 'MoneyOut', amount: 4.5 },
      { date: '2026-01-06', description: 'Lunch', direction: 'MoneyOut', amount: 12 },
    ], 'signedReversed');

    render(<SortScreen routes={routes} />);
    await openLayoutForm();
    fireEvent.click(screen.getByRole('button', { name: 'Preview the layout' }));

    const warning = await screen.findByRole('group', { name: 'Amount direction' });
    fireEvent.click(within(warning).getByRole('radio', { name: 'The signs are correct' }));
    // The control keeps the sign the preview read.
    expect((screen.getByLabelText('Money out shows as') as HTMLSelectElement).value).toBe('plus');

    await waitFor(() => expect(importButton().disabled).toBe(false));
    fireEvent.click(importButton());
    await waitFor(() => expect(calls.some((call) => call.url === '/api/imports/batch-1/import')).toBe(true));
    const imported = calls.find((call) => call.url === '/api/imports/batch-1/import');
    expect((imported?.body as { layout: unknown }).layout).toEqual({ amountLayout: 'signedReversed', debitsCarryMinus: false });
  });

  it('shows no warning when the amounts carry minus signs', async () => {
    installLayout([
      { date: '2026-01-05', description: 'Coffee', direction: 'MoneyOut', amount: -4.5 },
      { date: '2026-01-06', description: 'Refund', direction: 'MoneyIn', amount: 500 },
    ]);

    render(<SortScreen routes={routes} />);
    await openLayoutForm();
    fireEvent.click(screen.getByRole('button', { name: 'Preview the layout' }));

    await screen.findByRole('list', { name: 'Layout preview' });
    expect(screen.queryByRole('group', { name: 'Amount direction' })).toBeNull();
    // No pick is owed, so the import enables on the preview alone.
    await waitFor(() => expect(importButton().disabled).toBe(false));
  });

  it('shows no warning when every row is negative, since the signs carry the direction', async () => {
    installLayout([
      { date: '2026-01-05', description: 'Coffee', direction: 'MoneyOut', amount: -4.5 },
      { date: '2026-01-06', description: 'Lunch', direction: 'MoneyOut', amount: -12 },
    ]);

    render(<SortScreen routes={routes} />);
    await openLayoutForm();
    fireEvent.click(screen.getByRole('button', { name: 'Preview the layout' }));

    await screen.findByRole('list', { name: 'Layout preview' });
    expect(screen.queryByRole('group', { name: 'Amount direction' })).toBeNull();
    await waitFor(() => expect(importButton().disabled).toBe(false));
  });

  it('shows no warning when the layout uses separate debit and credit columns', async () => {
    installLayout([
      { date: '2026-01-05', description: 'Coffee', direction: 'MoneyOut', amount: 4.5 },
      { date: '2026-01-06', description: 'Lunch', direction: 'MoneyOut', amount: 12 },
    ], 'debitCredit');

    render(<SortScreen routes={routes} />);
    await openLayoutForm();
    fireEvent.click(screen.getByRole('button', { name: 'Preview the layout' }));

    await screen.findByRole('list', { name: 'Layout preview' });
    expect(screen.queryByRole('group', { name: 'Amount direction' })).toBeNull();
  });
});

// BG-244: R8's unsigned-amount warning only rendered for a queued CSV batch, but the paper flow
// always stages its batch, so an unsigned all-positive Amount column read every row as money in
// with no warning. The warning, the three radios (none pre-picked) and the disabled-until-choice
// post must also appear for a staged paper batch, and the pick must restate the staged rows.
describe('BG-244 a staged paper batch with an unsigned Amount column asks for the direction', () => {
  const pdfBatch = { id: 'batch-1', extension: '.pdf', status: 'staged', sourceName: 'p1-text-layer.pdf' };
  const stagedRows = (amounts: number[]) =>
    amounts.map((amount, i) => ({
      row: {
        id: `row-${i + 1}`,
        rowNumber: i + 1,
        date: '2026-02-03',
        description: 'Fernwood',
        amount,
        balance: null,
        status: 'pending',
        isExperimental: false,
        balanceCheckFailed: false,
        bankAccountId: bank.accountId,
      },
      suggestedCategoryAccountId: null,
    }));

  it('warns at Sort, pre-picks nothing, keeps Post off until a pick, and sends the pick', async () => {
    let amounts = [75, 20, 55];
    const calls = install((call) => {
      if (call.url === '/api/imports' && call.method === 'GET') return json([pdfBatch]);
      if (call.url === '/api/ledger/accounts') return json([bank, office]);
      if (call.url === '/api/vendors') return json({ vendors: [] });
      if (call.url === '/api/books/settings') return json({ kinds: [], current: null, years: [] });
      if (call.url === '/api/imports/batch-1/rows') return json(stagedRows(amounts));
      if (call.url === '/api/imports/batch-1/amount-direction' && call.method === 'GET') {
        return json({ applies: true, direction: 'MoneyIn' });
      }
      if (call.url === '/api/imports/batch-1/amount-direction' && call.method === 'POST') {
        amounts = [-75, -20, -55];
        return json({ rows: 3 });
      }
      if (call.url === '/api/imports/rows/row-1/post' && call.method === 'POST') return json({ id: 'entry-1' });
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open PDF batch' }));

    // The warning and the three radios appear, none pre-picked.
    const warning = await screen.findByRole('group', { name: 'Amount direction' });
    expect(warning.textContent).toContain('every row reads as money in');
    const out = within(warning).getByRole('radio', { name: 'All money out' }) as HTMLInputElement;
    const into = within(warning).getByRole('radio', { name: 'All money in' }) as HTMLInputElement;
    const kept = within(warning).getByRole('radio', { name: 'The signs are correct' }) as HTMLInputElement;
    expect(out.checked).toBe(false);
    expect(into.checked).toBe(false);
    expect(kept.checked).toBe(false);

    // Even with a category picked, Post stays off until a direction is picked.
    fireEvent.change(await screen.findByLabelText('Category for row 1'), { target: { value: office.accountId } });
    expect((screen.getByRole('button', { name: 'Post row 1' }) as HTMLButtonElement).disabled).toBe(true);
    expect((screen.getByRole('button', { name: /Post all ready/ }) as HTMLButtonElement).disabled).toBe(true);

    // The pick goes to the server as the real request body, then the rows reload restated.
    fireEvent.click(out);
    await waitFor(() =>
      expect(calls.some((c) => c.url === '/api/imports/batch-1/amount-direction' && c.method === 'POST')).toBe(true));
    const applied = calls.find((c) => c.url === '/api/imports/batch-1/amount-direction' && c.method === 'POST');
    expect(applied?.body).toEqual({ choice: 'out' });

    // With the direction confirmed and a category picked, the row posts with the real body.
    await waitFor(() =>
      expect((screen.getByRole('button', { name: 'Post row 1' }) as HTMLButtonElement).disabled).toBe(false));
    fireEvent.click(screen.getByRole('button', { name: 'Post row 1' }));
    await waitFor(() => expect(calls.some((c) => c.url === '/api/imports/rows/row-1/post')).toBe(true));
    const posted = calls.find((c) => c.url === '/api/imports/rows/row-1/post');
    expect(posted?.body).toEqual({
      categoryAccountId: office.accountId,
      allowDuplicate: false,
      reviewed: false,
      vendorId: null,
    });
  });

  it('shows no warning when the server says the column carries its own signs', async () => {
    install((call) => {
      if (call.url === '/api/imports' && call.method === 'GET') return json([pdfBatch]);
      if (call.url === '/api/ledger/accounts') return json([bank, office]);
      if (call.url === '/api/vendors') return json({ vendors: [] });
      if (call.url === '/api/books/settings') return json({ kinds: [], current: null, years: [] });
      if (call.url === '/api/imports/batch-1/rows') return json(stagedRows([-75, 20]));
      if (call.url === '/api/imports/batch-1/amount-direction' && call.method === 'GET') {
        return json({ applies: false, direction: null });
      }
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open PDF batch' }));
    await screen.findAllByText('Fernwood');
    expect(screen.queryByRole('group', { name: 'Amount direction' })).toBeNull();
  });
});

// TD-183: the confirm step names every column the import reads, and the table a Word or HTML file is read from.
describe('confirm step names the columns and the table (TD-183)', () => {
  const previewBody = (extra: Record<string, unknown> = {}) => ({
    layout: { amountLayout: 'signed', debitsCarryMinus: false },
    balanceCheck: 'passed',
    balanceBacksIt: true,
    rows: [{ date: '2026-01-02', description: 'COFFEE', direction: 'MoneyOut', amount: 4.5 }],
    balanceMeaning: 'available',
    balanceMeaningNote: null,
    columns: [
      { header: 'Transaction Date', role: 'date' },
      { header: 'Description', role: 'description' },
      { header: 'Amount', role: 'amount' },
      { header: 'Running Balance', role: 'balance' },
    ],
    notImported: ['Reference'],
    tableCount: 1,
    tableIndex: 0,
    ...extra,
  });

  it('names each column the import reads, and the column it will not import', async () => {
    install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension: '.csv', status: 'queued' }]);
      if (call.url === '/api/ledger/accounts') return json([bank]);
      if (call.url === '/api/imports/batch-1/layout-preview') return json(previewBody());
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Open CSV batch' }));
    fireEvent.change(screen.getByLabelText('Bank name'), { target: { value: 'Sample Bank' } });
    fireEvent.change(screen.getByLabelText('Bank account'), { target: { value: bank.accountId } });
    fireEvent.click(screen.getByRole('button', { name: 'Preview the layout' }));

    expect(await screen.findByText('Running Balance is read as the balance.')).toBeTruthy();
    expect(screen.getByText('Transaction Date is read as the date.')).toBeTruthy();
    expect(screen.getByText('Reference will not be imported.')).toBeTruthy();
  });

  it.each([['.docx', 'DOCX'], ['.html', 'HTML']])('says how many tables a %s file holds, and reads the table picked', async (extension, label) => {
    const calls = install((call) => {
      if (call.url === '/api/imports') return json([{ id: 'batch-1', extension, status: 'queued' }]);
      if (call.url === '/api/ledger/accounts') return json([bank]);
      if (call.url === '/api/imports/batch-1/layout-preview') return json(previewBody({ tableCount: 2, tableIndex: 0 }));
      if (call.url === '/api/imports/batch-1/layout-preview?tableIndex=1') {
        return json(previewBody({ tableCount: 2, tableIndex: 1, notImported: [] }));
      }
      return json({ error: 'unexpected' }, 500);
    });

    render(<SortScreen routes={routes} />);
    fireEvent.click(await screen.findByRole('button', { name: `Open ${label} batch` }));
    fireEvent.change(screen.getByLabelText('Bank name'), { target: { value: 'Sample Bank' } });
    fireEvent.change(screen.getByLabelText('Bank account'), { target: { value: bank.accountId } });
    fireEvent.click(screen.getByRole('button', { name: 'Preview the layout' }));

    expect(await screen.findByText('This file has 2 tables.')).toBeTruthy();
    const select = screen.getByLabelText('Table to read') as HTMLSelectElement;
    expect(select.value).toBe('0');
    fireEvent.change(select, { target: { value: '1' } });
    await waitFor(() => expect(calls.some((call) => call.url === '/api/imports/batch-1/layout-preview?tableIndex=1')).toBe(true));
  });
});
