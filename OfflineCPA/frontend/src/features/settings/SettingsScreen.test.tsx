import { fireEvent, render, screen } from '@testing-library/react';

import { afterEach, describe, expect, it, vi } from 'vitest';

import { SettingsScreen } from './SettingsScreen';

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

const attempts = {
  attempts: [
    { occurredAtUtc: '2026-12-02T10:15:00Z', adapter: 'maps-adapter', host: 'maps.example.invalid', result: 'Blocked' },
    { occurredAtUtc: '2026-12-01T08:00:00Z', adapter: 'weather-adapter', host: 'weather.example.invalid', result: 'Allowed' },
  ],
  blockedCount: 1,
  allowedCount: 1,
};

afterEach(() => {
  vi.unstubAllGlobals();
});

describe('SettingsScreen', () => {
  it('shows the Network tab with every attempt, the pills and the side panel counts', async () => {
    const fetchMock = vi.fn(async (url: string) => {
      if (String(url).startsWith('/api/network/attempts')) return json(attempts);
      return json({ error: 'unexpected' }, 500);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<SettingsScreen />);

    expect(screen.getByRole('heading', { name: 'Settings' })).toBeTruthy();
    expect(
      screen.getByText('Everything TrueBalance does stays on this computer. If anything ever tries to reach the internet, it is stopped and listed here.'),
    ).toBeTruthy();

    const when = await screen.findByText(new Date('2026-12-02T10:15:00Z').toLocaleString());
    expect(when).toBeTruthy();
    expect(screen.getByText('maps-adapter')).toBeTruthy();
    expect(screen.getByText('maps.example.invalid').className).toContain('mono');
    expect(screen.getByText('weather-adapter')).toBeTruthy();

    expect(screen.getByText('Blocked')).toBeTruthy();
    expect(screen.getByText('Allowed')).toBeTruthy();

    expect(screen.getByText('Network switch: Off')).toBeTruthy();
    expect(screen.getByText('Integrations on: None')).toBeTruthy();
    expect(screen.getByText('Blocked: 1')).toBeTruthy();
    expect(screen.getByText('Allowed: 1')).toBeTruthy();
    expect(
      screen.getByText('Only the name of what tried and the host are kept. No file, name or number from your books is ever in this list.'),
    ).toBeTruthy();

    expect(fetchMock.mock.calls.some((call) => String(call[0]).startsWith('/api/network/attempts'))).toBe(true);
    expect(screen.getByRole('button', { name: 'Remove plain copies' })).toBeTruthy();
    expect(screen.getByRole('button', { name: 'Rotate the data key' })).toBeTruthy();
  });

  it('removes plain copies and rotates the data key from the two vault controls', async () => {
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      const target = String(url);
      if (target.startsWith('/api/network/attempts')) return json({ attempts: [], blockedCount: 0, allowedCount: 0 });
      if (target === '/api/vault/processed-originals') return json({ count: 1, sentence: '1 plain file in processed has a sealed copy.' });
      if (target === '/api/vault/rotate-key') return json({ ok: true });
      return json({ error: 'unexpected' }, 500);
    }));

    render(<SettingsScreen />);
    fireEvent.click(screen.getByRole('button', { name: 'Remove plain copies' }));
    expect(await screen.findByRole('status')).toHaveProperty('textContent', '1 plain file in processed has a sealed copy.');
    fireEvent.click(screen.getByRole('button', { name: 'Rotate the data key' }));
    expect(await screen.findByText('Data key rotated.')).toBeTruthy();
  });

  it('shows the empty state when nothing has tried to go online', async () => {
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      if (String(url).startsWith('/api/network/attempts')) return json({ attempts: [], blockedCount: 0, allowedCount: 0 });
      return json({ error: 'unexpected' }, 500);
    }));

    render(<SettingsScreen />);

    expect(await screen.findByText('TrueBalance never sends your books anywhere. The Windows web component that draws this window may send Microsoft its own diagnostic data; see Privacy.')).toBeTruthy();
    expect(screen.queryByRole('table')).toBeNull();
  });

  it('shows a server error next to the list when the read fails', async () => {
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      if (String(url).startsWith('/api/network/attempts')) return json({ error: 'The books are locked.' }, 403);
      return json({ error: 'unexpected' }, 500);
    }));

    render(<SettingsScreen />);

    expect((await screen.findByRole('alert')).textContent).toContain('The books are locked.');
  });

  it('switches to the About tab, which shows only the app version', async () => {
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      if (String(url).startsWith('/api/network/attempts')) return json({ attempts: [], blockedCount: 0, allowedCount: 0 });
      return json({ error: 'unexpected' }, 500);
    }));

    render(<SettingsScreen />);
    await screen.findByText('TrueBalance never sends your books anywhere. The Windows web component that draws this window may send Microsoft its own diagnostic data; see Privacy.');

    fireEvent.click(screen.getByRole('tab', { name: 'About' }));
    expect(screen.getByRole('tab', { name: 'About' }).getAttribute('aria-selected')).toBe('true');
    expect(screen.getByText(/App version: /)).toBeTruthy();
    expect(screen.queryByText('TrueBalance never sends your books anywhere. The Windows web component that draws this window may send Microsoft its own diagnostic data; see Privacy.')).toBeNull();
  });
});
