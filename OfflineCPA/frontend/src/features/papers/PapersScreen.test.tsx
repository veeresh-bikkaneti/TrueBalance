import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { PapersScreen } from './PapersScreen';
import swappedPicked from './fixtures/review-swapped-account-1000.json';
import swappedNoAccount from './fixtures/review-swapped-no-account.json';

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

function install(handler: (call: Call) => Response) {
  const calls: Call[] = [];
  const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
    const method = init?.method ?? 'GET';
    // A FormData body (the upload) is not JSON; record it as null instead of throwing.
    let body: unknown = null;
    if (init?.body && typeof init.body === 'string') {
      try {
        body = JSON.parse(init.body);
      } catch {
        body = init.body;
      }
    }
    const call = { url, method, body };
    calls.push(call);
    return handler(call);
  });
  vi.stubGlobal('fetch', fetchMock);
  return calls;
}

const paperRow = {
  id: 'p1',
  fileName: 'statement.csv',
  format: 'csv',
  read: 'done',
  mask: 'done',
  identify: 'needsYou',
  layout: 'notReached',
  ready: 'notReached',
  suggestedKindId: 'statement',
  suggestedScore: 94,
  matchedTemplateName: null,
  status: 'Needs you',
  errorMessage: null,
};

const preview = {
  lines: [{ text: 'Statement Period 01/01/2026', page: 1, line: 1 }],
  tables: [
    {
      headers: ['Date', 'Description', 'Amount', 'Balance'],
      rows: [
        [
          { text: '01/02/2026', page: 1, row: 2, column: 0 },
          { text: 'Coffee shop', page: 1, row: 2, column: 1 },
          { text: '-4.50', page: 1, row: 2, column: 2 },
          { text: '995.50', page: 1, row: 2, column: 3 },
        ],
        [
          { text: '01/05/2026', page: 1, row: 3, column: 0 },
          { text: 'Client payment', page: 1, row: 3, column: 1 },
          { text: '200.00', page: 1, row: 3, column: 2 },
          { text: '1195.50', page: 1, row: 3, column: 3 },
        ],
      ],
    },
  ],
  warnings: [],
  suggestions: [
    {
      kindId: 'statement',
      displayName: 'Bank or card statement',
      enabled: true,
      score: 94,
      evidence: ['A date column in the table.'],
      destinationLabel: 'Goes to: Sort and post',
      fields: [
        { name: 'date', needed: true, meaning: 'The day the line posted.', type: 'Date' },
        { name: 'description', needed: true, meaning: 'What the line was for.', type: 'Text' },
        { name: 'amount', needed: true, meaning: 'The signed amount.', type: 'Amount' },
        { name: 'balance', needed: false, meaning: 'The running balance.', type: 'Balance' },
      ],
      guessedMap: { date: { column: 0 }, description: { column: 1 }, amount: { column: 2 }, balance: { column: 3 } },
    },
    {
      kindId: 'receipt',
      displayName: 'Receipt',
      enabled: false,
      score: 0,
      evidence: ['Coming next.'],
      destinationLabel: 'Goes to: Expenses (coming next)',
      fields: [],
      guessedMap: {},
    },
  ],
};

const layoutPaper = {
  ...paperRow,
  id: 'p2',
  fileName: 'layout.csv',
  identify: 'done',
  layout: 'needsYou',
  ready: 'notReached',
};

const readyPaper = {
  ...paperRow,
  id: 'p3',
  fileName: 'ready.csv',
  identify: 'done',
  layout: 'done',
  ready: 'needsYou',
};

const review = {
  templateName: 'My bank',
  matchedTemplate: false,
  records: [
    { values: { date: '01/02/2026', description: 'Coffee shop', amount: '-4.50', balance: '995.50' } },
    { values: { date: '01/05/2026', description: 'Client payment', amount: '200.00', balance: '1195.50' } },
    { values: { date: '01/10/2026', description: 'Payroll', amount: '-500.00', balance: '695.50' } },
  ],
  checks: [{ title: 'Balance adds up', status: 'passed', detail: 'The running balance matches the amounts.' }],
  addCount: 3,
  destinationLabel: 'Goes to: Sort and post',
  primaryLabel: 'Add 3 entries to the ledger',
  rowNotes: [null, null, null],
};

describe('PapersScreen', () => {
  it('keeps dates and amounts on one line on the check screen (BG-271)', async () => {
    install((call) => {
      if (call.url === '/api/papers') return json([{ ...paperRow, identify: 'done', layout: 'done', ready: 'needsYou' }]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json(preview);
      if (call.url === '/api/papers/p1/review') return json(review);
      return json([]);
    });
    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));
    await screen.findByRole('button', { name: 'Add 3 entries to the ledger' });
    const cell = (text: string) => screen.getAllByText(text).map((e) => e.closest('td')).find((td) => td?.closest('.data-grid'));
    expect(cell('1195.50')?.className).toContain('figure');
    expect(cell('01/05/2026')?.className).toContain('figure');
    expect(cell('Client payment')?.className).not.toContain('figure');
  });

  it('shows a check that did not run as neutral "not checked" and says so in a summary (BG-272)', async () => {
    install((call) => {
      if (call.url === '/api/papers') return json([{ ...paperRow, identify: 'done', layout: 'done', ready: 'needsYou' }]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json(preview);
      if (call.url === '/api/papers/p1/review')
        return json({ ...review, checks: [{ title: 'Balance adds up', status: 'notChecked', detail: 'No running balance on this paper.' }] });
      return json([]);
    });
    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));
    const pill = await screen.findByText('not checked');
    expect(pill.className).toBe('status-pill neutral');
    expect(pill.parentElement?.className).toBe('check-card neutral');
    expect(screen.getByText('1 check did not run. Look at those yourself.')).toBeTruthy();
  });

  it('says "not checked" until an account is picked, then warns about swapped signs', async () => {
    // Both reviews were captured from the running app, so this test can't drift into a made-up answer.
    install((call) => {
      if (call.url === '/api/papers') return json([{ ...paperRow, identify: 'done', layout: 'done', ready: 'needsYou' }]);
      if (call.url === '/api/ledger/accounts') return json([{ accountId: 'a1', code: '1000', name: 'Checking', type: 'asset', isActive: true, accountKind: 'bank' }]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json(preview);
      if (call.url.startsWith('/api/papers/p1/review')) return json(call.url.includes('bankAccountId=a1') ? swappedPicked : swappedNoAccount);
      return json([]);
    });
    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));
    const card = async () => (await screen.findByText('Balance adds up')).closest('.check-card')?.textContent;
    expect(await card()).toContain('not checked');
    expect(await card()).not.toContain('passed');

    fireEvent.change(await screen.findByLabelText('Bank account'), { target: { value: 'a1' } });
    await waitFor(async () => expect(await card()).toContain('The signs look swapped for this account'));
    expect(await card()).toContain('warning');
  });

  it('renders the inbox stages from the API and the batch counts', async () => {
    install((call) => {
      if (call.url === '/api/papers') return json([paperRow]);
      return json({ error: 'unexpected' }, 500);
    });
    render(<PapersScreen />);
    const row = await screen.findByText('statement.csv');
    expect(row).toBeTruthy();
    const bar = screen.getByLabelText('Stages');
    expect(bar.querySelectorAll('.seg.done').length).toBe(2);
    expect(bar.querySelectorAll('.seg.needs').length).toBe(1);
    expect(bar.querySelectorAll('.seg.idle').length).toBe(2);
    expect(screen.getByText(/Need you: 1/)).toBeTruthy();
    expect(screen.getByText(/Ready: 0/)).toBeTruthy();
  });

  it.each([
    ['after the person picks it', { ...paperRow, suggestedKindId: 'receipt' }],
    ['on reopening with the kind saved', { ...paperRow, suggestedKindId: 'receipt', kindId: 'expense-report', identify: 'done', layout: 'needsYou' }],
  ])('pre-fills the columns for the confirmed kind, not the suggested one, %s', async (_name, row) => {
    const fields = [{ name: 'purpose', needed: true, meaning: 'Why it was spent.', type: 'Text' }];
    const kindOf = (kindId: string, displayName: string, guessedMap: object) => ({
      kindId, displayName, enabled: true, score: 50, evidence: [], destinationLabel: 'Goes to: Expenses', fields, guessedMap,
    });
    install((call) => {
      if (call.url === '/api/papers') return json([row]);
      if (call.url.startsWith('/api/papers/p1/preview'))
        return json({
          ...preview,
          suggestions: [kindOf('receipt', 'Receipt', {}), kindOf('expense-report', 'Expense report', { purpose: { column: 1 } })],
        });
      if (call.url === '/api/papers/p1/kind') return json({ id: 'p1', kindId: 'expense-report', layoutStage: 'needsYou', readyStage: 'notReached', templateId: null });
      return json([]);
    });
    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));
    if (row.identify === 'needsYou') {
      fireEvent.click(await screen.findByRole('radio', { name: /Expense report/ }));
      fireEvent.click(screen.getByRole('button', { name: /Confirm: Expense report/ }));
    }
    const column = (await screen.findByLabelText('Column for purpose')) as HTMLSelectElement;
    expect(column.selectedOptions[0].textContent).not.toBe('Not on this paper');
    expect(column.value).toBe('1');
  });

  it('lights a column when its field row is focused on the layout screen', async () => {
    install((call) => {
      if (call.url === '/api/papers') return json([paperRow]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json(preview);
      if (call.url === '/api/papers/p1/kind') return json({ id: 'p1', kindId: 'statement', layoutStage: 'needsYou', readyStage: 'notReached', templateId: null });
      return json({ error: 'unexpected' }, 500);
    });
    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));
    fireEvent.click(await screen.findByRole('button', { name: /Confirm: Bank or card statement/ }));
    const fieldRow = (await screen.findByLabelText('Column for amount')).closest('.field-row') as HTMLElement;
    fireEvent.focus(fieldRow);
    await waitFor(() => {
      expect(document.querySelectorAll('td.lit').length).toBeGreaterThan(0);
      expect(document.querySelector('th.lit-head')).toBeTruthy();
    });
  });

  it('shows the exact count on the check screen primary button and posts it', async () => {
    const calls = install((call) => {
      if (call.url === '/api/papers') return json([{ ...paperRow, identify: 'done', layout: 'done', ready: 'needsYou' }]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json(preview);
      if (call.url === '/api/papers/p1/review') return json(review);
      if (call.url === '/api/ledger/accounts') return json([{ accountId: 'a1', code: '1000', name: 'Checking', type: 'asset', isActive: true, accountKind: 'bank' }]);
      if (call.url === '/api/papers/p1/add') return json({ destination: 'import', batchId: 'b1', added: 3 });
      return json({ error: 'unexpected' }, 500);
    });
    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));
    const button = await screen.findByRole('button', { name: 'Add 3 entries to the ledger' });
    expect(button).toBeTruthy();
    const accountSelect = screen.getByLabelText('Bank account');
    await screen.findByRole('option', { name: '1000 Checking' });
    fireEvent.change(accountSelect, { target: { value: 'a1' } });
    fireEvent.click(button);
    await waitFor(() => {
      expect(calls.some((c) => c.url === '/api/papers/p1/add' && c.method === 'POST' && (c.body as { bankAccountId: string }).bankAccountId === 'a1')).toBe(true);
    });
    expect(await screen.findByText(/Added 3 to the import batch/)).toBeTruthy();
  });

  it('lets the person pick the header row and guesses the columns again from it (BG-283)', async () => {
    let picked = false;
    const before = {
      ...preview,
      headerLines: [
        { cells: ['Sample Bank of Nowhere'], canPick: false },
        { cells: ['Buchung', 'Wofuer', 'Summe'], canPick: true },
        { cells: ['01/02/2026', 'Sample shop', '-4.50'], canPick: true },
      ],
      headerLine: -1,
    };
    const calls = install((call) => {
      if (call.url === '/api/papers') return json([{ ...paperRow, identify: 'done', layout: 'needsYou' }]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json(picked ? { ...before, headerLine: 1 } : before);
      if (call.url === '/api/papers/p1/header-row') {
        picked = true;
        return json({ id: 'p1' });
      }
      return json({ error: 'unexpected' }, 500);
    });
    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));
    expect(await screen.findByText(/We found no row that holds the column names/)).toBeTruthy();
    expect((screen.getByLabelText('Row 1') as HTMLInputElement).disabled).toBe(true);
    fireEvent.click(screen.getByLabelText('Row 2'));
    fireEvent.click(screen.getByRole('button', { name: 'Use this row' }));
    expect(await screen.findByText(/We guessed row 2 holds the column names/)).toBeTruthy();
    expect(calls.find((c) => c.url === '/api/papers/p1/header-row')?.body).toEqual({ line: 1 });
  });

  it('says which rows post to an earlier year and names the count before Add (F1/BG-202)', async () => {
    const priorYearReview = {
      ...review,
      records: [
        { values: { date: '2025-12-20', description: 'Year end fee', amount: '-12.00', balance: '900.00' } },
        { values: { date: '2025-12-28', description: 'Interest', amount: '1.50', balance: '901.50' } },
        { values: { date: '01/05/2026', description: 'Client payment', amount: '200.00', balance: '1101.50' } },
      ],
      rowNotes: [null, null, null],
    };
    const calls = install((call) => {
      if (call.url === '/api/papers') return json([{ ...paperRow, identify: 'done', layout: 'done', ready: 'needsYou' }]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json(preview);
      if (call.url === '/api/papers/p1/review') return json(priorYearReview);
      if (call.url === '/api/books/settings') return json({ kinds: [], current: { kind: 'business', taxYear: 2026 } });
      if (call.url === '/api/ledger/accounts') return json([{ accountId: 'a1', code: '1000', name: 'Checking', type: 'asset', isActive: true, accountKind: 'bank' }]);
      if (call.url === '/api/papers/p1/add') return json({ destination: 'import', batchId: 'b1', added: 3 });
      return json({ error: 'unexpected' }, 500);
    });
    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));

    // The two rows dated in 2025 say so, in the same words the journal form and Sort use. The 2026 row is silent.
    expect(await screen.findAllByText('This posts to 2025')).toHaveLength(2);
    expect(screen.queryByText(/This posts to 2026/)).toBeNull();

    fireEvent.change(await screen.findByLabelText('Bank account'), { target: { value: 'a1' } });
    fireEvent.click(screen.getByRole('button', { name: 'Add 3 entries to the ledger' }));

    // One confirm names the count, and nothing is added until the owner answers.
    expect(await screen.findByText(/2 rows post to 2025/)).toBeTruthy();
    expect(calls.some((c) => c.url === '/api/papers/p1/add')).toBe(false);
    fireEvent.click(screen.getByRole('button', { name: 'Add anyway' }));
    await waitFor(() => {
      expect(calls.some((c) => c.url === '/api/papers/p1/add' && c.method === 'POST')).toBe(true);
    });
  });

  it('on a trip log, a trip with no purpose gets "Leave this trip out" and the button count drops', async () => {
    const tripPreview = {
      ...preview,
      suggestions: [
        {
          kindId: 'trip-log',
          displayName: 'Trip log (mileage)',
          enabled: true,
          score: 95,
          evidence: ['A miles column.'],
          destinationLabel: 'Goes to: Mileage log',
          fields: [
            { name: 'date', needed: true, meaning: 'The day of the trip.', type: 'Date' },
            { name: 'destination', needed: true, meaning: 'Where you went.', type: 'Text' },
            { name: 'purpose', needed: true, meaning: 'The business purpose.', type: 'Text' },
            { name: 'miles', needed: false, meaning: 'Miles driven.', type: 'Number' },
          ],
          guessedMap: { date: { column: 0 }, destination: { column: 1 }, purpose: { column: 2 }, miles: { column: 3 } },
        },
      ],
    };
    const tripReview = {
      templateName: 'My log',
      matchedTemplate: false,
      records: [
        { values: { date: '01/03/2026', destination: 'Client office', purpose: 'Meeting', miles: '12.5' } },
        { values: { date: '01/07/2026', destination: 'Airport', purpose: '', miles: '30.0' } },
      ],
      checks: [{ title: 'Every business trip has a purpose', status: 'warning', detail: '1 business trip(s) have no purpose.' }],
      addCount: 2,
      destinationLabel: 'Goes to: Mileage log',
      primaryLabel: 'Add 2 trips to the mileage log',
      rowNotes: [null, null],
    };
    const calls = install((call) => {
      if (call.url === '/api/papers')
        return json([{ ...paperRow, identify: 'done', layout: 'done', ready: 'needsYou', suggestedKindId: 'trip-log', fileName: 'trips.csv' }]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json(tripPreview);
      if (call.url === '/api/papers/p1/review') return json(tripReview);
      if (call.url === '/api/papers/p1/review?leftOut=1')
        return json({ ...tripReview, checks: [{ title: 'Business miles', status: 'passed', detail: '12.5 business miles across 1 trip.' }] });
      if (call.url === '/api/papers/p1/add') return json({ destination: 'mileage-log', batchId: 'p1', added: 1 });
      return json({ error: 'unexpected' }, 500);
    });

    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('trips.csv'));

    const button = await screen.findByRole('button', { name: 'Add 2 trips to the mileage log' });
    expect(button).toBeTruthy();

    fireEvent.click(screen.getByRole('button', { name: 'Leave this trip out' }));
    await waitFor(() =>
      expect(screen.getByRole('button', { name: 'Add 1 trip to the mileage log' })).toBeTruthy(),
    );

    expect(await screen.findByText(/12\.5 business miles across 1 trip\./)).toBeTruthy();

    fireEvent.click(screen.getByRole('button', { name: 'Add 1 trip to the mileage log' }));
    await waitFor(() =>
      expect(
        calls.some(
          (c) =>
            c.url === '/api/papers/p1/add' &&
            c.method === 'POST' &&
            Array.isArray((c.body as { leftOutRows?: unknown }).leftOutRows) &&
            (c.body as { leftOutRows: number[] }).leftOutRows.includes(1),
        ),
      ).toBe(true),
    );
    expect(await screen.findByText(/Added 1 to the mileage log/)).toBeTruthy();
  });

  it('on a trip log, bad miles keep Add off until each bad trip is left out (BG-247)', async () => {
    const tripPreview = {
      ...preview,
      suggestions: [
        {
          kindId: 'trip-log',
          displayName: 'Trip log (mileage)',
          enabled: true,
          score: 95,
          evidence: ['A miles column.'],
          destinationLabel: 'Goes to: Mileage log',
          fields: [
            { name: 'date', needed: true, meaning: 'The day of the trip.', type: 'Date' },
            { name: 'destination', needed: true, meaning: 'Where you went.', type: 'Text' },
            { name: 'purpose', needed: true, meaning: 'The business purpose.', type: 'Text' },
            { name: 'miles', needed: false, meaning: 'Miles driven.', type: 'Number' },
          ],
          guessedMap: { date: { column: 0 }, destination: { column: 1 }, purpose: { column: 2 }, miles: { column: 3 } },
        },
      ],
    };
    const tripReview = {
      templateName: 'My log',
      matchedTemplate: false,
      records: [
        { values: { date: '01/01/2026', destination: 'Client office', purpose: 'Meeting', miles: '12.35' } },
        { values: { date: '01/02/2026', destination: 'Client office', purpose: 'Meeting', miles: '0' } },
        { values: { date: '01/03/2026', destination: 'Client office', purpose: 'Meeting', miles: '-4' } },
        { values: { date: '01/04/2026', destination: 'Client office', purpose: 'Meeting', miles: '1.234' } },
        { values: { date: '01/05/2026', destination: 'Client office', purpose: 'Meeting', miles: '', odometerStart: '100', odometerEnd: '90' } },
      ],
      checks: [{ title: 'Every business trip has a purpose', status: 'warning', detail: '1 business trip(s) have no purpose.' }],
      addCount: 5,
      destinationLabel: 'Goes to: Mileage log',
      primaryLabel: 'Add 5 trips to the mileage log',
      rowNotes: [null, null, null, null, null],
    };
    const calls = install((call) => {
      if (call.url === '/api/papers')
        return json([{ ...paperRow, identify: 'done', layout: 'done', ready: 'needsYou', suggestedKindId: 'trip-log', fileName: 'trips.csv' }]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json(tripPreview);
      if (call.url === '/api/papers/p1/review') return json(tripReview);
      if (call.url === '/api/papers/p1/review?leftOut=1')
        return json({ ...tripReview, checks: [{ title: 'Business miles', status: 'passed', detail: '12.5 business miles across 1 trip.' }] });
      if (call.url === '/api/papers/p1/add') return json({ destination: 'mileage-log', batchId: 'p1', added: 1 });
      return json({ error: 'unexpected' }, 500);
    });

    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('trips.csv'));

    const add = await screen.findByRole('button', { name: /trips to the mileage log/ });
    expect((add as HTMLButtonElement).disabled).toBe(true);
    expect(screen.getByText('Miles must be more than 0.')).toBeTruthy();
    expect(screen.getAllByText('Miles cannot be negative.')).toHaveLength(2);
    expect(screen.getByText('Use at most 2 decimal places, like 12.35.')).toBeTruthy();

    screen.getAllByRole('button', { name: 'Leave this trip out' }).forEach((x) => fireEvent.click(x));
    fireEvent.click(await screen.findByRole('button', { name: 'Add 1 trip to the mileage log' }));
    await waitFor(() =>
      expect(calls.find((c) => c.url === '/api/papers/p1/add')?.body).toMatchObject({ leftOutRows: [1, 2, 3, 4] }),
    );
  });

  it('marks rows already on file on the check screen', async () => {
    const dupReview = {
      ...review,
      addCount: 2,
      primaryLabel: 'Add 2 entries to the ledger',
      rowNotes: ['Already in Expenses', null, 'Already in Expenses'],
    };
    install((call) => {
      if (call.url === '/api/papers') return json([{ ...paperRow, identify: 'done', layout: 'done', ready: 'needsYou' }]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json(preview);
      if (call.url === '/api/papers/p1/review') return json(dupReview);
      if (call.url === '/api/ledger/accounts') return json([{ accountId: 'a1', code: '1000', name: 'Checking', type: 'asset', isActive: true, accountKind: 'bank' }]);
      return json({ error: 'unexpected' }, 500);
    });

    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));
    expect((await screen.findAllByText('Already in Expenses')).length).toBe(2);
    expect(await screen.findByRole('button', { name: 'Add 2 entries to the ledger' })).toBeTruthy();
  });

  it('names every stage in words, so the bar is not colour alone', async () => {
    install((call) => (call.url === '/api/papers' ? json([paperRow]) : json({ error: 'unexpected' }, 500)));
    render(<PapersScreen />);
    const bar = await screen.findByLabelText('Stages');
    const segments = Array.from(bar.querySelectorAll('.seg'));
    expect(segments.map((seg) => seg.textContent)).toEqual(['Read', 'Mask', 'Identify', 'Layout', 'Ready']);
  });

  it('opens every paper in the inbox, and each card draws its own step', async () => {
    // Each card is served a payload with one list left out, because the wire can do that.
    // Every card must still draw its own step rather than blank the window.
    const cards = [
      {
        paper: paperRow,
        preview: { lines: preview.lines, tables: preview.tables, warnings: preview.warnings },
        step: 'What is it?',
      },
      {
        paper: layoutPaper,
        preview: { lines: preview.lines, warnings: preview.warnings, suggestions: preview.suggestions },
        step: 'Save template and read',
      },
      {
        paper: readyPaper,
        preview,
        review: { ...review, checks: undefined },
        step: 'Add 3 entries to the ledger',
      },
    ];
    for (const card of cards) {
      // The inbox holds all three papers; each pass opens one of them.
      install((call) => {
        if (call.url === '/api/papers') return json([paperRow, layoutPaper, readyPaper]);
        if (call.url.startsWith(`/api/papers/${card.paper.id}/preview`)) return json(card.preview);
        if (card.review && call.url === `/api/papers/${card.paper.id}/review`) return json(card.review);
        if (call.url === '/api/ledger/accounts') return json([{ accountId: 'a1', code: '1000', name: 'Checking', type: 'asset', isActive: true, accountKind: 'bank' }]);
        return json({ error: 'unexpected' }, 500);
      });
      const view = render(<PapersScreen />);
      fireEvent.click(await screen.findByText(card.paper.fileName));
      expect(await screen.findByText(card.step)).toBeTruthy();
      expect(view.container.textContent).not.toBe('');
      view.unmount();
    }
  });

  it('shows the reader warning on the kind step', async () => {
    const warning = '2 lines above the header were skipped.';
    install((call) => {
      if (call.url === '/api/papers') return json([paperRow]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json({ ...preview, warnings: [warning] });
      return json({ error: 'unexpected' }, 500);
    });
    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));
    expect(await screen.findByText(warning)).toBeTruthy();
  });

  it('draws the kind step when the preview leaves suggestions out', async () => {
    // A payload without the key at all: the screen must not try to read it.
    const noSuggestions = { lines: preview.lines, tables: preview.tables, warnings: preview.warnings };
    install((call) => {
      if (call.url === '/api/papers') return json([paperRow]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json(noSuggestions);
      return json({ error: 'unexpected' }, 500);
    });
    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));
    expect(await screen.findByText('What is it?')).toBeTruthy();
    expect(screen.getByRole('button', { name: 'Confirm: this kind' })).toBeTruthy();
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('draws the layout step when the preview leaves tables out', async () => {
    const noTables = { lines: preview.lines, warnings: preview.warnings, suggestions: preview.suggestions };
    install((call) => {
      if (call.url === '/api/papers') return json([layoutPaper]);
      if (call.url.startsWith('/api/papers/p2/preview')) return json(noTables);
      return json({ error: 'unexpected' }, 500);
    });
    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('layout.csv'));
    expect(await screen.findByRole('button', { name: 'Save template and read' })).toBeTruthy();
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('shows the amount layout in words, never as the stored code name', async () => {
    install((call) => {
      if (call.url === '/api/papers') return json([paperRow]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json(preview);
      if (call.url === '/api/papers/p1/kind') return json({ id: 'p1', kindId: 'statement', layoutStage: 'needsYou', readyStage: 'notReached', templateId: null });
      return json({ error: 'unexpected' }, 500);
    });
    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));
    fireEvent.click(await screen.findByRole('button', { name: /Confirm: Bank or card statement/ }));
    const select = await screen.findByLabelText('Amount layout');
    const words = Array.from(select.querySelectorAll('option')).map((option) => option.textContent);
    expect(words).not.toContain('SignedReversed');
    expect(words).not.toContain('DebitCredit');
    expect(words).toContain('One signed amount, signs swapped');
  });

  // BG-173 + BG-179 (decision 8): one inbox rule drives the chips and the counter.
  it('counts every unimported paper by the one inbox rule, not by status alone', async () => {
    const papers = [
      { ...paperRow, id: 'p1', fileName: 'a.csv', status: 'Needs you', ready: 'needsYou' },
      { ...paperRow, id: 'p2', fileName: 'b.csv', status: "Can't read", ready: 'failed' },
      { ...paperRow, id: 'p3', fileName: 'c.csv', status: 'Ready', ready: 'done' },
    ];
    install((call) => (call.url === '/api/papers' ? json(papers) : json({ error: 'unexpected' }, 500)));
    render(<PapersScreen />);

    // The unreadable paper is unimported too: it needs a person just like the rest.
    expect(await screen.findByText(/Need you: 2/)).toBeTruthy();
    expect(screen.getByText(/Ready: 1/)).toBeTruthy();

    // The Needs you chip lists both unimported papers and not the imported one.
    fireEvent.click(screen.getByRole('button', { name: 'Needs you (2)' }));
    expect(screen.getByText('b.csv')).toBeTruthy();
    expect(screen.queryByText('c.csv')).toBeNull();
  });

  // BG-170 (decision 10): the bank picker uses the kind-based list, labels are names.
  it('lists only bank and card accounts in the bank picker, labeled with their names', async () => {
    install((call) => {
      if (call.url === '/api/papers') return json([{ ...paperRow, identify: 'done', layout: 'done', ready: 'needsYou' }]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json(preview);
      if (call.url === '/api/papers/p1/review') return json(review);
      if (call.url === '/api/ledger/accounts') {
        return json([
          { accountId: 'a1', code: '1000', name: 'Checking', type: 'asset', isActive: true, accountKind: 'bank' },
          { accountId: 'a2', code: '2000', name: 'Store card', type: 'liability', isActive: true, accountKind: 'creditcard' },
          { accountId: 'a3', code: '1500', name: 'Equipment', type: 'asset', isActive: true, accountKind: 'fixedasset' },
          { accountId: 'a4', code: '5000', name: 'Rent', type: 'expense', isActive: true, accountKind: null },
          { accountId: 'a5', code: '1100', name: 'Old savings', type: 'asset', isActive: false, accountKind: 'bank' },
        ]);
      }
      return json({ error: 'unexpected' }, 500);
    });
    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));

    const select = (await screen.findByLabelText('Bank account')) as HTMLSelectElement;
    const labels = Array.from(select.querySelectorAll('option')).map((option) => option.textContent ?? '');
    expect(labels).toContain('1000 Checking');
    expect(labels).toContain('2000 Store card');
    expect(labels).not.toContain('1500 Equipment');
    expect(labels).not.toContain('5000 Rent');
    expect(labels).not.toContain('1100 Old savings');
    // No raw id ever reaches the label.
    expect(labels.some((label) => /[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}/i.test(label))).toBe(false);
  });

  // BG-186 (decision 11): a paper that would fail at Add never looks Ready — the
  // bank-account check Add runs is shown at review, and Add stays off until it passes.
  it('shows the bank-account check at review and keeps Add off until an account is picked', async () => {
    install((call) => {
      if (call.url === '/api/papers') return json([{ ...paperRow, identify: 'done', layout: 'done', ready: 'needsYou' }]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json(preview);
      if (call.url === '/api/papers/p1/review') return json(review);
      if (call.url === '/api/ledger/accounts') {
        return json([{ accountId: 'a1', code: '1000', name: 'Checking', type: 'asset', isActive: true, accountKind: 'bank' }]);
      }
      return json({ error: 'unexpected' }, 500);
    });
    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));

    const add = (await screen.findByRole('button', { name: 'Add 3 entries to the ledger' })) as HTMLButtonElement;
    expect(add.disabled).toBe(true);
    expect(screen.getByText('Pick the bank account these lines belong to.')).toBeTruthy();

    fireEvent.change(screen.getByLabelText('Bank account'), { target: { value: 'a1' } });
    expect((screen.getByRole('button', { name: 'Add 3 entries to the ledger' }) as HTMLButtonElement).disabled).toBe(false);
  });

  // BG-186: the backend review now runs every check Add runs and answers Add's own sentence,
  // so the screen shows that sentence and keeps Add off. Shape change covered here.
  it('shows the refusal the server gives and keeps Add off on a paper Add would refuse', async () => {
    const refused = { ...review, refusal: 'This paper was already added on 2026-01-05.' };
    install((call) => {
      if (call.url === '/api/papers') return json([{ ...paperRow, identify: 'done', layout: 'done', ready: 'needsYou' }]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json(preview);
      if (call.url.startsWith('/api/papers/p1/review')) return json(refused);
      if (call.url === '/api/ledger/accounts') {
        return json([{ accountId: 'a1', code: '1000', name: 'Checking', type: 'asset', isActive: true, accountKind: 'bank' }]);
      }
      return json({ error: 'unexpected' }, 500);
    });
    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));

    expect(await screen.findByText('This paper was already added on 2026-01-05.')).toBeTruthy();
    const add = (await screen.findByRole('button', { name: 'Add 3 entries to the ledger' })) as HTMLButtonElement;
    expect(add.disabled).toBe(true);
  });

  // BG-199: the bank account picked for one statement must not follow the user onto the next
  // paper. Opening a card statement after a bank statement starts with nothing picked and Add off.
  it('opens a second paper with no bank account picked and Add off', async () => {
    const cardPaper = { ...paperRow, id: 'p4', fileName: 'card.csv', identify: 'done', layout: 'done', ready: 'needsYou' };
    const bankPaper = { ...paperRow, identify: 'done', layout: 'done', ready: 'needsYou' };
    install((call) => {
      if (call.url === '/api/papers') return json([bankPaper, cardPaper]);
      if (call.url.startsWith('/api/papers/p1/preview') || call.url.startsWith('/api/papers/p4/preview')) return json(preview);
      if (call.url === '/api/papers/p1/review' || call.url === '/api/papers/p4/review') return json(review);
      if (call.url === '/api/ledger/accounts') {
        return json([
          { accountId: 'a1', code: '1000', name: 'Checking', type: 'asset', isActive: true, accountKind: 'bank' },
          { accountId: 'a2', code: '2000', name: 'Store card', type: 'liability', isActive: true, accountKind: 'card' },
        ]);
      }
      return json({ error: 'unexpected' }, 500);
    });
    render(<PapersScreen />);

    fireEvent.click(await screen.findByText('statement.csv'));
    await screen.findByRole('option', { name: '1000 Checking' });
    fireEvent.change(screen.getByLabelText('Bank account'), { target: { value: 'a1' } });
    expect((screen.getByRole('button', { name: 'Add 3 entries to the ledger' }) as HTMLButtonElement).disabled).toBe(false);

    fireEvent.click(screen.getByRole('button', { name: 'Back to inbox' }));
    fireEvent.click(await screen.findByText('card.csv'));

    const select = (await screen.findByLabelText('Bank account')) as HTMLSelectElement;
    expect(select.value).toBe('');
    expect((screen.getByRole('button', { name: 'Add 3 entries to the ledger' }) as HTMLButtonElement).disabled).toBe(true);
  });

  // BG-208 (round 8): Back to inbox then reopening the SAME paper keeps the bank-account pick
  // AND the review judges that pick, so Add stays on. The review route runs Add's own
  // bank-account check, so a review asked without the account answers with Add's refusal.
  // A different paper still starts with nothing picked (the BG-199 test above).
  it('keeps the bank account pick and Add on when the same paper is opened again', async () => {
    const bankPaper = { ...paperRow, identify: 'done', layout: 'done', ready: 'needsYou' };
    install((call) => {
      if (call.url === '/api/papers') return json([bankPaper]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json(preview);
      if (call.url.startsWith('/api/papers/p1/review')) {
        return json(
          call.url.includes('bankAccountId=a1')
            ? review
            : { ...review, refusal: 'Pick the bank account these lines belong to.' },
        );
      }
      if (call.url === '/api/ledger/accounts') {
        return json([
          { accountId: 'a1', code: '1000', name: 'Checking', type: 'asset', isActive: true, accountKind: 'bank' },
          { accountId: 'a2', code: '2000', name: 'Store card', type: 'liability', isActive: true, accountKind: 'card' },
        ]);
      }
      return json({ error: 'unexpected' }, 500);
    });
    render(<PapersScreen />);

    fireEvent.click(await screen.findByText('statement.csv'));
    await screen.findByRole('option', { name: '1000 Checking' });
    fireEvent.change(screen.getByLabelText('Bank account'), { target: { value: 'a1' } });
    const addButton = () => screen.getByRole('button', { name: 'Add 3 entries to the ledger' }) as HTMLButtonElement;
    await waitFor(() => expect(addButton().disabled).toBe(false));

    fireEvent.click(screen.getByRole('button', { name: 'Back to inbox' }));
    fireEvent.click(await screen.findByText('statement.csv'));

    const select = (await screen.findByLabelText('Bank account')) as HTMLSelectElement;
    expect(select.value).toBe('a1');
    await waitFor(() => expect(addButton().disabled).toBe(false));
    expect(screen.queryByText('Pick the bank account these lines belong to.')).toBeNull();
  });

  // BG-190: a paper that was already added and is opened again must not offer Add again.
  it('offers Add again on a discarded paper, even while the server asks for an account', async () => {
    install((call) => {
      if (call.url === '/api/papers') return json([{ ...paperRow, identify: 'done', layout: 'done', ready: 'done', status: 'Ready' }]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json(preview);
      if (call.url === '/api/papers/p1/review') return json({ ...review, alreadyAdded: false, refusal: 'Pick the account first.' });
      if (call.url === '/api/ledger/accounts') return json([]);
      return json({ error: 'unexpected' }, 500);
    });
    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));
    expect(await screen.findByText('Pick the account first.')).toBeTruthy();
    expect(screen.queryByText(/already added/)).toBeNull();
    expect(screen.getByRole('button', { name: review.primaryLabel })).toBeTruthy();
  });

  it('does not offer Add again on a paper that was already added', async () => {
    install((call) => {
      if (call.url === '/api/papers') {
        return json([{ ...paperRow, identify: 'done', layout: 'done', ready: 'done', status: 'Ready' }]);
      }
      if (call.url.startsWith('/api/papers/p1/preview')) return json(preview);
      // BG-190: the server's own already-added sentence, answered for a paper whose rows are on file.
      if (call.url === '/api/papers/p1/review') {
        return json({ ...review, alreadyAdded: true, refusal: 'This paper was already added. Nothing was saved twice.' });
      }
      if (call.url === '/api/ledger/accounts') {
        return json([{ accountId: 'a1', code: '1000', name: 'Checking', type: 'asset', isActive: true, accountKind: 'bank' }]);
      }
      return json({ error: 'unexpected' }, 500);
    });
    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));

    // The read-only line and the server's refusal banner both draw; one match each, exact.
    expect(
      await screen.findByText('This paper is already in Sort and post. Nothing here adds it again.'),
    ).toBeTruthy();
    expect(await screen.findByText('This paper was already added. Nothing was saved twice.')).toBeTruthy();
    expect(screen.queryByRole('button', { name: /Add \d+ entries/ })).toBeNull();
    expect(screen.queryByRole('button', { name: /Add \d+ trips/ })).toBeNull();
  });

  // BG-219: a paper marked added whose rows are nowhere is recoverable. The server answers
  // the review with no refusal, so Add comes back instead of the read-only dead end.
  it('offers Add again on a marked-added paper whose rows are gone', async () => {
    install((call) => {
      if (call.url === '/api/papers') {
        return json([{ ...paperRow, identify: 'done', layout: 'done', ready: 'done', status: 'Ready' }]);
      }
      if (call.url.startsWith('/api/papers/p1/preview')) return json(preview);
      if (call.url === '/api/papers/p1/review') return json({ ...review, refusal: null });
      if (call.url === '/api/ledger/accounts') {
        return json([{ accountId: 'a1', code: '1000', name: 'Checking', type: 'asset', isActive: true, accountKind: 'bank' }]);
      }
      return json({ error: 'unexpected' }, 500);
    });
    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));

    expect(await screen.findByText('Add 3 entries to the ledger')).toBeTruthy();
    expect(screen.queryByText(/This paper was already added/)).toBeNull();
  });

  // BG-220: one drop is one upload, even when the drop and the file input both fire.
  it('uploads a double drop once', async () => {
    const calls = install((call) => {
      if (call.method === 'POST' && call.url === '/api/papers') return json({ ids: ['n1'] });
      if (call.url === '/api/papers') return json([]);
      return json({ error: 'unexpected' }, 500);
    });
    render(<PapersScreen />);
    const dropzone = screen.getByText('Drop files here').closest('.dropzone') as HTMLElement;
    const file = new File(['Date,Description,Amount\n'], 'statement.csv', { type: 'text/csv' });
    const drop = { dataTransfer: { files: [file] } };

    fireEvent.drop(dropzone, drop);
    fireEvent.drop(dropzone, drop);

    await waitFor(() => expect(calls.filter((c) => c.method === 'POST' && c.url === '/api/papers')).toHaveLength(1));
  });

  // BG-189: when the preview truncates rows, the notice the backend sends is shown.
  it('shows the row-count notice when the preview cuts rows', async () => {
    install((call) => {
      if (call.url === '/api/papers') return json([paperRow]);
      if (call.url.startsWith('/api/papers/p1/preview')) {
        return json({
          ...preview,
          rowCountNotice: 'Showing 12 of 13 rows. Narrow the file or raise the row limit to see the rest.',
        });
      }
      return json({ error: 'unexpected' }, 500);
    });
    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));

    expect(await screen.findByText(/Showing 12 of 13 rows/)).toBeTruthy();
  });

  // BG-189: when nothing is cut, no notice is shown.
  it('shows no row-count notice when nothing is cut', async () => {
    install((call) => {
      if (call.url === '/api/papers') return json([paperRow]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json({ ...preview, rowCountNotice: null });
      return json({ error: 'unexpected' }, 500);
    });
    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));

    await screen.findByText('What is it?');
    expect(screen.queryByText(/Showing \d+ of \d+ rows/)).toBeNull();
  });

  // BG-168: opening a second paper must not show the first paper's template name
  // in the layout banner. The bank paper loads a review with its template name;
  // the trip log then opens into the layout step and the banner must not read
  // the bank's template name from stale review state.
  it('does not show a stale template name when opening a second paper into the layout step', async () => {
    const bankReview = {
      ...review,
      templateName: 'Bank Template',
      matchedTemplate: true,
    };
    const tripPreview = {
      ...preview,
      suggestions: [
        {
          kindId: 'trip-log',
          displayName: 'Trip log (mileage)',
          enabled: true,
          score: 90,
          evidence: ['A date column and a miles column.'],
          destinationLabel: 'Goes to: Mileage log',
          fields: [
            { name: 'date', needed: true, meaning: 'The day of the trip.', type: 'Date' },
            { name: 'miles', needed: true, meaning: 'The miles driven.', type: 'Number' },
          ],
          guessedMap: { date: { column: 0 }, miles: { column: 2 } },
        },
      ],
    };
    install((call) => {
      if (call.url === '/api/papers') {
        return json([
          { ...paperRow, id: 'p1', fileName: 'bank.csv', identify: 'done', layout: 'done', ready: 'needsYou', status: 'Ready' },
          { ...paperRow, id: 'p2', fileName: 'trips.csv', identify: 'done', layout: 'needsYou', ready: 'notReached', suggestedKindId: 'trip-log' },
        ]);
      }
      if (call.url.startsWith('/api/papers/p1/preview')) return json(preview);
      if (call.url === '/api/papers/p1/review') return json(bankReview);
      if (call.url.startsWith('/api/papers/p2/preview')) return json(tripPreview);
      if (call.url === '/api/ledger/accounts') return json([]);
      return json({ error: 'unexpected' }, 500);
    });

    render(<PapersScreen />);

    // Open the bank paper — it goes to the review step and loads its review.
    fireEvent.click(await screen.findByText('bank.csv'));
    fireEvent.click(await screen.findByRole('button', { name: 'Use this template' }));
    await screen.findByText(/Add \d+ entries/);

    // Back to the inbox, then open the trip log — it goes to the layout step.
    fireEvent.click(screen.getByRole('button', { name: 'Back to inbox' }));
    fireEvent.click(await screen.findByText('trips.csv'));

    // The layout banner must not show the bank paper's template name.
    await screen.findByText('New layout. TrueBalance guessed every column below from the headings. Check them, name it, done.');
    expect(screen.queryByText(/Bank Template/)).toBeNull();
  });
});

// BG-196 (R-155): a 700-character description made a 4157 px cell in the real window, because
// the preview sheet lets a long cell stretch instead of wrapping. jsdom cannot measure layout,
// so this reads the stylesheet from disk the way the BG-181 test does; the real window is round 6.
describe('BG-196 a long description wraps in the preview', () => {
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

  it('gives the preview cell a wrap rule so a 700-character description cannot stretch it', async () => {
    const long = 'B'.repeat(700);
    install((call) => {
      if (call.url === '/api/papers') return json([paperRow]);
      if (call.url.startsWith('/api/papers/p1/preview')) {
        return json({
          ...preview,
          tables: [
            {
              headers: ['Date', 'Description'],
              rows: [
                [
                  { text: '01/02/2026', page: 1, row: 2, column: 0 },
                  { text: long, page: 1, row: 2, column: 1 },
                ],
              ],
            },
          ],
        });
      }
      return json({ error: 'unexpected' }, 500);
    });

    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));

    const cell = (await screen.findByText(long)).closest('td');
    expect(cell?.className).toContain('preview-cell');

    const css = readStylesheet('src/features/papers/papers.css');
    const rule = new RegExp(String.raw`\.preview-cell[^{}]*\{([^}]*)\}`).exec(css);
    expect(rule, 'papers.css has no .preview-cell rule').not.toBeNull();
    expect(rule?.[1]).toMatch(/overflow-wrap|word-wrap|word-break/);
  });
});

// BG-200: Add is off until the bank account is picked, and the account list is only read when
// the review opens. When that read fails, the review must offer the retry itself instead of
// leaving Add off until the person happens to click the empty list.
describe('BG-200 a failed account read offers its own retry', () => {
  it('keeps Add off and reloads the list from the review', async () => {
    let failAccounts = true;
    install((call) => {
      if (call.url === '/api/papers') return json([{ ...paperRow, identify: 'done', layout: 'done', ready: 'needsYou' }]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json(preview);
      if (call.url === '/api/papers/p1/review') return json(review);
      if (call.url === '/api/ledger/accounts') {
        if (failAccounts) return json({ error: 'The accounts could not be read.' }, 500);
        return json([{ accountId: 'a1', code: '1000', name: 'Checking', type: 'asset', isActive: true, accountKind: 'bank' }]);
      }
      return json({ error: 'unexpected' }, 500);
    });

    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));

    const add = (await screen.findByRole('button', { name: 'Add 3 entries to the ledger' })) as HTMLButtonElement;
    expect(add.disabled).toBe(true);

    failAccounts = false;
    fireEvent.click(await screen.findByRole('button', { name: 'Load your accounts again' }));

    await screen.findByRole('option', { name: '1000 Checking' });
    fireEvent.change(screen.getByLabelText('Bank account'), { target: { value: 'a1' } });
    expect((screen.getByRole('button', { name: 'Add 3 entries to the ledger' }) as HTMLButtonElement).disabled).toBe(false);
  });
});

describe('PapersScreen, the fixes v1.0.2 lands', () => {
  it('keeps the kind the person confirmed when a paper is reopened with no template (BG-211)', async () => {
    // The row carries the kind saved on the paper; the suggestion is a different, disabled kind.
    const saved = { ...paperRow, kindId: 'receipt' };
    install((call) => {
      if (call.url === '/api/papers') return json([saved]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json(preview);
      return json({ error: 'unexpected' }, 500);
    });

    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));

    const checked = await screen.findByRole('radio', { checked: true });
    expect(checked.textContent).toContain('Receipt');
  });

  it('lists the lines it could not read instead of failing the whole paper (BG-215)', async () => {
    install((call) => {
      if (call.url === '/api/papers') return json([readyPaper]);
      if (call.url.startsWith('/api/papers/p3/preview')) return json(preview);
      if (call.url.startsWith('/api/papers/p3/review')) {
        return json({
          ...review,
          addCount: 2,
          records: review.records.slice(0, 2),
          rowNotes: [null, null],
          notRead: [{ row: 4, text: 'Totals | | -500.00', reason: 'No readable date on this line.' }],
        });
      }
      if (call.url === '/api/ledger/accounts') return json([]);
      return json({ error: 'unexpected' }, 500);
    });

    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('ready.csv'));

    expect(await screen.findByText(/^\d+ lines? not read$/)).toBeTruthy();
    expect(screen.getByText(/Totals \| \| -500.00/)).toBeTruthy();
  });

  it.each([
    ['no line is listed, as on a trip log', [], [], true],
    ['the lines can be added by hand', [{ row: 1, text: 'Deposit 5.00', reason: 'Above the column header.', skippedLine: 0 }], [], false],
    ['every line was typed in', [], [{ line: 0, date: '2025-12-31', description: 'Deposit', amount: 5 }], false],
  ])('says lines were skipped unless the hand list does: %s (BG-286)', async (_, notRead, handLines, shown) => {
    const warning = '1 line above the header was skipped.';
    install((call) => {
      if (call.url === '/api/papers') return json([readyPaper]);
      if (call.url.startsWith('/api/papers/p3/preview')) return json({ ...preview, warnings: [warning] });
      if (call.url.startsWith('/api/papers/p3/review')) return json({ ...review, matchedTemplate: false, notRead, handLines });
      if (call.url === '/api/ledger/accounts') return json([]);
      return json({ error: 'unexpected' }, 500);
    });
    const view = render(<PapersScreen />);
    fireEvent.click(await screen.findByText('ready.csv'));
    await waitFor(() => expect(view.container.querySelector('.check-cards')).toBeTruthy());
    expect([...view.container.querySelectorAll('.review-step > p.muted')].some((p) => p.textContent === warning)).toBe(shown);
  });

  it('keeps the warning when the hand list covers only some of the skipped lines (BG-307)', async () => {
    const warning = '3 lines above the header were skipped.';
    install((call) => {
      if (call.url === '/api/papers') return json([readyPaper]);
      if (call.url.startsWith('/api/papers/p3/preview')) return json({ ...preview, warnings: [warning] });
      if (call.url.startsWith('/api/papers/p3/review'))
        return json({
          ...review,
          matchedTemplate: false,
          notRead: [{ row: 1, text: 'Deposit 5.00', reason: 'Above the column header.', skippedLine: 0 }],
        });
      if (call.url === '/api/ledger/accounts') return json([]);
      return json({ error: 'unexpected' }, 500);
    });
    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('ready.csv'));
    expect(await screen.findByText('1 line above the header was skipped.')).toBeTruthy();
    expect(screen.getByText(warning)).toBeTruthy();
  });

  it.each([false, true])('offers Remove for a typed line only before Add (already added: %s)', async (alreadyAdded) => {
    let handLines = [{ line: 0, date: '2026-01-05', description: 'Deposit', amount: 42.1 }];
    const calls = install((call) => {
      if (call.method === 'DELETE') {
        handLines = [];
        return json({ id: 'p3', line: 0 });
      }
      if (call.url === '/api/papers') return json([readyPaper]);
      if (call.url.startsWith('/api/papers/p3/preview')) return json(preview);
      if (call.url.startsWith('/api/papers/p3/review')) return json({ ...review, matchedTemplate: false, alreadyAdded, handLines });
      if (call.url === '/api/ledger/accounts') return json([]);
      return json({ error: 'unexpected' }, 500);
    });
    const view = render(<PapersScreen />);
    fireEvent.click(await screen.findByText('ready.csv'));
    await waitFor(() => expect(view.container.querySelector('.check-cards')).toBeTruthy());
    const remove = () => screen.queryByRole('button', { name: 'Remove typed line, Jan 5 2026, 42.10' });
    if (alreadyAdded) {
      expect(remove()).toBeNull();
      return;
    }
    fireEvent.click(remove()!);
    await waitFor(() => expect(remove()).toBeNull());
    expect(calls.some((c) => c.method === 'DELETE' && c.url === '/api/papers/p3/skipped-lines/0')).toBe(true);
  });

  it('opens a saved template for correction from the papers route (BG-216)', async () => {
    window.location.hash = '#/papers?fix=t1';
    const calls = install((call) => {
      if (call.url === '/api/templates/t1') {
        return json({
          id: 't1',
          name: 'My bank',
          kindId: 'statement',
          format: 'csv',
          fieldMap: { date: { column: 0 }, description: { column: 1 }, amount: { column: 2 } },
          options: { dateStyle: 'MM/dd/yyyy', amountLayout: 'Signed' },
          papers: [{ id: 'p2', fileName: 'layout.csv', status: 'Needs you', layout: 'needsYou', ready: 'notReached' }],
        });
      }
      if (call.url === '/api/papers') return json([layoutPaper]);
      if (call.url.startsWith('/api/papers/p2/preview')) return json(preview);
      return json({ error: 'unexpected' }, 500);
    });

    render(<PapersScreen />);

    expect(await screen.findByText(/Fixing the columns for “My bank”/)).toBeTruthy();
    expect(screen.getByRole('button', { name: 'Save and re-read' })).toBeTruthy();
    expect(calls.some((c) => c.url === '/api/templates/t1')).toBe(true);
    window.location.hash = '';
  });
});

// BG-245: the Amount layout pick must travel as the stored code name, not the words on the
// option. The options carried no value attribute, so the label text was saved and the backend's
// enum parse silently fell back to Signed; "signs swapped" and "separate debit and credit"
// picks had no effect.
describe('BG-245 the Amount layout pick saves its code name', () => {
  const reachLayoutStep = async () => {
    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));
    fireEvent.click(await screen.findByRole('button', { name: /Confirm: Bank or card statement/ }));
    return (await screen.findByLabelText('Amount layout')) as HTMLSelectElement;
  };

  it('sends the picked layout as its enum name, not its label text', async () => {
    const calls = install((call) => {
      if (call.url === '/api/papers') return json([paperRow]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json(preview);
      if (call.url === '/api/papers/p1/kind') {
        return json({ id: 'p1', kindId: 'statement', layoutStage: 'needsYou', readyStage: 'notReached', templateId: null });
      }
      if (call.url === '/api/papers/p1/template' && call.method === 'POST') return json({ id: 'p1', templateId: 't1' });
      if (call.url === '/api/papers/p1/review') return json(review);
      if (call.url === '/api/ledger/accounts') return json([]);
      return json({ error: 'unexpected' }, 500);
    });

    const select = await reachLayoutStep();
    // Pick by the words the person reads; the option's own value is what gets stored.
    const option = Array.from(select.querySelectorAll('option'))
      .find((o) => o.textContent === 'One signed amount, signs swapped');
    expect(option).toBeTruthy();
    fireEvent.change(select, { target: { value: (option as HTMLOptionElement).value } });
    fireEvent.change(screen.getByLabelText('Template name'), { target: { value: 'My bank' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save template and read' }));

    await waitFor(() => expect(calls.some((c) => c.url === '/api/papers/p1/template')).toBe(true));
    const saved = calls.find((c) => c.url === '/api/papers/p1/template');
    expect((saved?.body as { options: { amountLayout: string } }).options.amountLayout).toBe('SignedReversed');
  });

  it('does not carry a template name over to the next layout', async () => {
    install((call) => {
      if (call.url === '/api/papers') return json([paperRow]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json(preview);
      if (call.url === '/api/papers/p1/kind') {
        return json({ id: 'p1', kindId: 'statement', layoutStage: 'needsYou', readyStage: 'notReached', templateId: null });
      }
      if (call.url === '/api/ledger/accounts') return json([]);
      return json({ error: 'unexpected' }, 500);
    });

    await reachLayoutStep();
    fireEvent.change(screen.getByLabelText('Template name'), { target: { value: 'Old bank' } });
    fireEvent.click(screen.getByRole('button', { name: 'Back to inbox' }));
    fireEvent.click(await screen.findByText('statement.csv'));
    fireEvent.click(await screen.findByRole('button', { name: /Confirm: Bank or card statement/ }));
    await screen.findByLabelText('Amount layout');
    expect((screen.getByLabelText('Template name') as HTMLInputElement).value).toBe('');
  });

  it('sends DebitCredit when separate debit and credit columns are picked', async () => {
    const calls = install((call) => {
      if (call.url === '/api/papers') return json([paperRow]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json(preview);
      if (call.url === '/api/papers/p1/kind') {
        return json({ id: 'p1', kindId: 'statement', layoutStage: 'needsYou', readyStage: 'notReached', templateId: null });
      }
      if (call.url === '/api/papers/p1/template' && call.method === 'POST') return json({ id: 'p1', templateId: 't1' });
      if (call.url === '/api/papers/p1/review') return json(review);
      if (call.url === '/api/ledger/accounts') return json([]);
      return json({ error: 'unexpected' }, 500);
    });

    const select = await reachLayoutStep();
    const option = Array.from(select.querySelectorAll('option'))
      .find((o) => o.textContent === 'Separate debit and credit columns');
    expect(option).toBeTruthy();
    fireEvent.change(select, { target: { value: (option as HTMLOptionElement).value } });
    fireEvent.change(screen.getByLabelText('Template name'), { target: { value: 'My bank' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save template and read' }));

    await waitFor(() => expect(calls.some((c) => c.url === '/api/papers/p1/template')).toBe(true));
    const saved = calls.find((c) => c.url === '/api/papers/p1/template');
    expect((saved?.body as { options: { amountLayout: string } }).options.amountLayout).toBe('DebitCredit');
  });
});

// BG-131: the five stage names have to be readable without a screen reader, the Needs you
// pill must not sit on the same hit target as those stages, and Open is not Leave out or Put back.
describe('BG-131 paper card', () => {
  it('shows visible stage words, a Needs you pill that is not the stage hit target, and separate Open, Leave out, and Put back buttons', async () => {
    install((call) => {
      if (call.url === '/api/papers') {
        return json([
          paperRow,
          {
            ...paperRow,
            id: 'p9',
            fileName: 'parked.csv',
            status: 'Left out',
            leftOutOnPurpose: true,
            leftOutReason: 'Not this year',
          },
        ]);
      }
      return json({ error: 'unexpected' }, 500);
    });
    render(<PapersScreen />);

    const card = (await screen.findByText('statement.csv')).closest('li') as HTMLElement;
    const parked = screen.getByText('parked.csv').closest('li') as HTMLElement;
    const bar = within(card).getByLabelText('Stages');
    const segments = Array.from(bar.querySelectorAll('.seg'));
    const visibleWords = (el: Element) => {
      const copy = el.cloneNode(true) as HTMLElement;
      copy.querySelectorAll('.vh').forEach((node) => node.remove());
      return (copy.textContent ?? '').replace(/\s+/g, ' ').trim();
    };
    expect(segments.map(visibleWords)).toEqual(['Read', 'Mask', 'Identify', 'Layout', 'Ready']);

    const pill = card.querySelector('.status-pill') as HTMLElement;
    expect(pill.textContent).toBe('Needs you');
    const hit = (el: Element) => el.closest('button, a, [role="button"]') ?? el;
    const pillHit = hit(pill);
    for (const seg of segments) {
      expect(hit(seg)).not.toBe(pillHit);
      expect(pill.contains(seg)).toBe(false);
      expect(seg.contains(pill)).toBe(false);
    }

    const open = within(card).getByRole('button', { name: 'Open statement.csv' });
    const leave = within(card).getByRole('button', { name: 'Leave statement.csv out of the books' });
    const openParked = within(parked).getByRole('button', { name: 'Open parked.csv' });
    const putBack = within(parked).getByRole('button', { name: 'Put parked.csv back in the inbox' });
    for (const button of [open, leave, openParked, putBack]) {
      expect(button.tabIndex).toBeGreaterThanOrEqual(0);
      expect((button as HTMLButtonElement).disabled).toBe(false);
    }
    expect(open.contains(leave)).toBe(false);
    expect(leave.contains(open)).toBe(false);
    expect(openParked.contains(putBack)).toBe(false);
    expect(putBack.contains(openParked)).toBe(false);
    expect(open.contains(bar)).toBe(false);
    expect(bar.contains(pill)).toBe(false);
  });
});

describe('a saved-template match (BG-241)', () => {
  it('asks before reading with the template, shows the map, and posts nothing until confirmed', async () => {
    const calls = install((call) => {
      if (call.url === '/api/papers') return json([{ ...paperRow, identify: 'done', layout: 'done', ready: 'needsYou' }]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json(preview);
      if (call.url === '/api/papers/p1/review')
        return json({ ...review, matchedTemplate: true, templateName: 'Checking Jan', templateId: 't1', mappedColumns: ['date: Posted Date'] });
      if (call.url === '/api/ledger/accounts') return json([]);
      return json({ error: 'unexpected' }, 500);
    });
    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));

    expect(await screen.findByText('Read with template Checking Jan?')).toBeTruthy();
    expect(screen.getByText('date: Posted Date')).toBeTruthy();
    expect(screen.getByRole('button', { name: 'Change the map' })).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'Add 3 entries to the ledger' })).toBeNull();

    fireEvent.click(screen.getByRole('button', { name: 'Use this template' }));
    expect(await screen.findByRole('button', { name: 'Add 3 entries to the ledger' })).toBeTruthy();
    expect(calls.some((c) => c.method === 'POST' && c.url.endsWith('/add'))).toBe(false);
  });
});

describe('BG-241 "Change the map" keeps the options the template was saved with', () => {
  it('sends every stored option back when only the map screen is saved', async () => {
    const stored = {
      dateStyle: 'dd/MM/yyyy',
      amountLayout: 'Indicator',
      debitsCarryMinus: true,
      moneyInMarker: 'CR',
      moneyOutMarker: 'DR',
      balanceMeaning: 'AmountOwed',
    };
    const calls = install((call) => {
      if (call.url === '/api/papers') return json([{ ...paperRow, identify: 'done', layout: 'done', ready: 'needsYou' }]);
      if (call.url.startsWith('/api/papers/p1/preview')) return json(preview);
      if (call.url === '/api/papers/p1/review')
        return json({ ...review, matchedTemplate: true, templateName: 'Checking Jan', templateId: 't1', mappedColumns: [] });
      if (call.url === '/api/templates/t1')
        return json({
          id: 't1',
          name: 'Checking Jan',
          kindId: 'statement',
          format: 'csv',
          fieldMap: { date: { column: 0 }, description: { column: 1 }, amount: { column: 2 } },
          options: stored,
          papers: [],
        });
      if (call.url === '/api/ledger/accounts') return json([]);
      return json({ error: 'unexpected' }, 500);
    });
    render(<PapersScreen />);
    fireEvent.click(await screen.findByText('statement.csv'));
    fireEvent.click(await screen.findByRole('button', { name: 'Change the map' }));
    fireEvent.click(await screen.findByRole('button', { name: 'Save and re-read' }));

    await vi.waitFor(() => expect(calls.some((c) => c.method === 'PUT')).toBe(true));
    const sent = calls.find((c) => c.method === 'PUT')!.body;
    expect((typeof sent === 'string' ? JSON.parse(sent) : sent).options).toEqual(stored);
  });
});
