import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { MileageScreen } from './MileageScreen';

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
    const call = { url, method: init?.method ?? 'GET', body: init?.body ? JSON.parse(String(init.body)) : null };
    calls.push(call);
    return handler(call);
  });
  vi.stubGlobal('fetch', fetchMock);
  return calls;
}

const year = {
  year: 2026,
  totalBusinessMiles: 46.5,
  totalMiles: 51.5,
  byVehicle: [{ vehicle: 'Sedan', businessMiles: 46.5, totalMiles: 51.5 }],
  windows: [{ from: '2026-01-01', to: '2026-06-30', miles: 46.5, rate: 0.725, amount: 33.71 }],
  mileageAmount: 33.71,
  trips: [
    {
      id: 't1', date: '2026-01-03', purpose: 'Client meeting', miles: 12.5,
      startOdometer: 10000, endOdometer: 10012.5, destination: 'Client office',
      startingPoint: 'Home', vehicle: 'Sedan', sourcePaperId: 'p1', isPersonal: false, tripType: 'Business',
    },
    {
      id: 't2', date: '2026-02-01', purpose: 'personal', miles: 5,
      startOdometer: 10012.5, endOdometer: 10017.5, destination: 'Home',
      startingPoint: 'Work', vehicle: 'Sedan', sourcePaperId: null, isPersonal: true, tripType: 'Personal',
    },
  ],
};

describe('MileageScreen', () => {
  it('shows each rate window and sends the picked trip type (TD-046)', async () => {
    const calls = install((call) => (call.method === 'GET' ? json(year) : json({ updated: 't1' })));
    render(<MileageScreen />);

    fireEvent.click(await screen.findByRole('button', { name: 'Edit trip on 2026-01-03' }));
    expect(screen.getByRole('cell', { name: 'Jan 1 2026 to Jun 30 2026' })).toBeTruthy();
    fireEvent.change(screen.getByLabelText('Trip type'), { target: { value: 'Commuting' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save changes' }));

    await waitFor(() => expect(screen.getByText('Trip changed.')).toBeTruthy());
    expect(calls.find((c) => c.method === 'PUT')?.body).toMatchObject({ tripType: 'Commuting' });
  });

  it('changes a trip from its row and saves it with PUT', async () => {
    const calls = install((call) => (call.method === 'GET' ? json(year) : json({ updated: 't1' })));
    render(<MileageScreen />);

    fireEvent.click(await screen.findByRole('button', { name: 'Edit trip on 2026-01-03' }));
    fireEvent.change(screen.getByLabelText('Miles'), { target: { value: '14' } });
    fireEvent.change(screen.getByLabelText('Odometer end'), { target: { value: '10014' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save changes' }));

    await waitFor(() => expect(screen.getByText('Trip changed.')).toBeTruthy());
    const put = calls.find((c) => c.method === 'PUT');
    expect(put?.url).toBe('/api/mileage/t1');
    expect(put?.body).toMatchObject({ miles: 14, purpose: 'Client meeting' });
  });

  it('groups trips by month with totals and adds a trip with the same checks', async () => {
    const calls = install((call) => {
      if (call.url.startsWith('/api/mileage') && call.method === 'GET') return json(year);
      if (call.url === '/api/mileage' && call.method === 'POST') return json({ id: 't3' });
      return json({ error: 'nope' }, 400);
    });

    render(<MileageScreen />);

    await waitFor(() => expect(screen.getByText('2026-01')).toBeTruthy());
    expect(screen.getByText('Client meeting')).toBeTruthy();
    expect(screen.getByText('46.5 business miles · 51.5 total miles in 2026')).toBeTruthy();
    expect(screen.getByText('Sedan: 46.5 business / 51.5 total mi')).toBeTruthy();
    expect(screen.getByText('Personal', { selector: '.status-pill' })).toBeTruthy();
    expect(screen.getByText('Total miles for the year')).toBeTruthy();

    fireEvent.click(screen.getByText('Add a trip'));
    fireEvent.change(screen.getByLabelText('Date'), { target: { value: '2026-03-01' } });
    fireEvent.change(screen.getByLabelText('Destination'), { target: { value: 'Client' } });
    fireEvent.change(screen.getByLabelText('Business purpose'), { target: { value: 'Client call' } });
    fireEvent.change(screen.getByLabelText('Miles'), { target: { value: '10' } });
    fireEvent.change(screen.getByLabelText('Odometer start'), { target: { value: '10017.5' } });
    fireEvent.change(screen.getByLabelText('Odometer end'), { target: { value: '10027.5' } });
    fireEvent.click(screen.getByRole('button', { name: 'Add trip' }));

    await waitFor(() => expect(screen.getByText('Trip added to the log.')).toBeTruthy());
    const post = calls.find((c) => c.url === '/api/mileage' && c.method === 'POST');
    expect(post).toBeTruthy();
    expect((post!.body as { purpose: string }).purpose).toBe('Client call');
  });

  it('shows the books tax year, not the computer clock, in the year picker', async () => {
    const booksYear = new Date().getFullYear() - 3;
    const calls = install((call) => {
      if (call.url === '/api/books/settings') {
        return json({ kinds: [], current: { kind: 'sole-proprietor', taxYear: booksYear } });
      }
      if (call.url.startsWith('/api/mileage') && call.method === 'GET') {
        return json({ ...year, year: booksYear, trips: [], byVehicle: [], totalBusinessMiles: 0, totalMiles: 0 });
      }
      return json({ error: 'nope' }, 400);
    });

    render(<MileageScreen />);

    await waitFor(() =>
      expect((screen.getByLabelText('Year') as HTMLInputElement).value).toBe(String(booksYear)),
    );
    // The log itself is read for the books' year too, not for the year on the clock.
    expect(calls.some((call) => call.url === `/api/mileage?year=${booksYear}`)).toBe(true);
  });

  // BG-197: the delete route shipped in BG-187, but the log had no control that calls it.
  it('deletes a trip after a confirm step and reloads the log', async () => {
    let trips = year.trips;
    const calls = install((call) => {
      if (call.url.startsWith('/api/mileage') && call.method === 'GET') return json({ ...year, trips });
      if (call.url === '/api/mileage/t1' && call.method === 'DELETE') {
        trips = trips.filter((trip) => trip.id !== 't1');
        return json({ deleted: 't1' });
      }
      return json({ error: 'nope' }, 400);
    });

    render(<MileageScreen />);
    await waitFor(() => expect(screen.getByText('Client meeting')).toBeTruthy());

    fireEvent.click(screen.getByRole('button', { name: 'Delete trip on 2026-01-03' }));
    // Nothing leaves the books until the user confirms.
    expect(calls.some((call) => call.method === 'DELETE')).toBe(false);
    expect(screen.getByText(/Delete this trip\?/)).toBeTruthy();

    fireEvent.click(screen.getByRole('button', { name: 'Delete trip' }));

    await waitFor(() => expect(calls.some((call) => call.url === '/api/mileage/t1' && call.method === 'DELETE')).toBe(true));
    await waitFor(() => expect(screen.queryByText('Client meeting')).toBeNull());
    expect(screen.getByText('Trip deleted from the log.')).toBeTruthy();
  });

  // BG-197: a locked year refuses the delete with the lock sentence, and the trip stays.
  it('keeps the trip and shows the lock sentence when the year is locked', async () => {
    install((call) => {
      if (call.url.startsWith('/api/mileage') && call.method === 'GET') return json(year);
      if (call.url === '/api/mileage/t1' && call.method === 'DELETE') {
        return json({ error: "Period 'January 2026' is locked; reopen the period before making changes." }, 400);
      }
      return json({ error: 'nope' }, 400);
    });

    render(<MileageScreen />);
    await waitFor(() => expect(screen.getByText('Client meeting')).toBeTruthy());

    fireEvent.click(screen.getByRole('button', { name: 'Delete trip on 2026-01-03' }));
    fireEvent.click(screen.getByRole('button', { name: 'Delete trip' }));

    await waitFor(() => expect(screen.getByRole('alert').textContent).toContain('is locked'));
    expect(screen.getByText('Client meeting')).toBeTruthy();
  });

  it('shows the server error when adding a trip without a purpose', async () => {
    install((call) => {
      if (call.url.startsWith('/api/mileage') && call.method === 'GET') return json(year);
      if (call.url === '/api/mileage' && call.method === 'POST')
        return json({ error: 'A business trip needs a purpose.' }, 400);
      return json({ error: 'nope' }, 400);
    });

    render(<MileageScreen />);
    await waitFor(() => expect(screen.getByText('2026-01')).toBeTruthy());
    fireEvent.click(screen.getByText('Add a trip'));
    fireEvent.change(screen.getByLabelText('Date'), { target: { value: '2026-03-01' } });
    fireEvent.change(screen.getByLabelText('Miles'), { target: { value: '10' } });
    fireEvent.click(screen.getByRole('button', { name: 'Add trip' }));

    await waitFor(() => expect(screen.getByRole('alert').textContent).toContain('needs a purpose'));
  });
});
