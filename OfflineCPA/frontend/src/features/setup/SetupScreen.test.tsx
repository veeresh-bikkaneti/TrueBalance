import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { SetupScreen, type BookSettings } from './SetupScreen';

const kinds = [
  { kind: 'household', label: 'Household', description: 'Budget and spending. No tax-form map.', taxYears: [] },
  { kind: 'sole-proprietor', label: 'Sole proprietor or single-member LLC', description: 'Maps to Schedule C.', taxYears: [2025, 2026] },
];

const json = (body: unknown) => new Response(JSON.stringify(body), { status: 200 });

afterEach(() => {
  vi.unstubAllGlobals();
});

describe('SetupScreen', () => {
  it('lists the kinds and the tax years before any books exist', async () => {
    const fetchMock = vi.fn().mockResolvedValue(json({ kinds, current: null } satisfies BookSettings));
    vi.stubGlobal('fetch', fetchMock);

    render(<SetupScreen />);

    expect(await screen.findByRole('heading', { name: 'Who are these books for?' })).toBeTruthy();
    expect(screen.getByLabelText(/Sole proprietor or single-member LLC/)).toBeTruthy();
    // Household has no tax map, so the year appears only once a kind with maps is picked.
    expect(screen.queryByLabelText('Tax year')).toBeNull();
    fireEvent.click(screen.getByLabelText(/Sole proprietor or single-member LLC/));
    expect(screen.getByLabelText('Tax year')).toBeTruthy();
    expect(screen.getByRole('button', { name: 'Set up books' })).toBeTruthy();
    expect(fetchMock.mock.calls[0][0]).toBe('/api/books/settings');
  });

  it('shows the saved settings read-only once they exist, with no form', async () => {
    const current = { kind: 'sole-proprietor', chartName: 'Sole proprietor', accountCount: 42, taxYear: 2026, taxFormMap: 'Schedule C' };
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(json({ kinds, current })));

    render(<SetupScreen />);

    expect(await screen.findByRole('heading', { name: 'Your books are set up' })).toBeTruthy();
    expect(screen.getByText('Sole proprietor, 42 accounts')).toBeTruthy();
    expect(screen.getByText('Schedule C')).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'Set up books' })).toBeNull();
    await waitFor(() => expect(screen.queryByLabelText('Tax year')).toBeNull());
  });
});
