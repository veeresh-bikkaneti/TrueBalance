import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { TemplatesScreen } from './TemplatesScreen';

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
  vi.stubGlobal(
    'fetch',
    vi.fn(async (url: string, init?: RequestInit) => {
      const call = { url, method: init?.method ?? 'GET', body: init?.body ? JSON.parse(String(init.body)) : null };
      calls.push(call);
      return handler(call);
    }),
  );
  return calls;
}

const template = {
  id: 't1',
  name: 'My bank',
  kindId: 'statement',
  format: 'csv',
  timesUsed: 3,
  lastUsedUtc: '2026-01-10T00:00:00Z',
  layoutConfirmed: true,
};

describe('TemplatesScreen', () => {
  it('lists templates, renames through PUT, and deletes only after the in-page confirm', async () => {
    const calls = install((call) => {
      if (call.url.startsWith('/api/templates') && call.method === 'GET') return json([template]);
      if (call.url === '/api/templates/t1' && call.method === 'PUT') return json({ id: 't1', name: 'Renamed' });
      if (call.url === '/api/templates/t1' && call.method === 'DELETE') return json({ deleted: true });
      return json([template]);
    });
    render(<TemplatesScreen />);
    expect(await screen.findByText('My bank')).toBeTruthy();

    fireEvent.click(screen.getByRole('button', { name: 'Rename' }));
    fireEvent.change(screen.getByLabelText('New template name'), { target: { value: 'Renamed' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save name' }));
    await waitFor(() => {
      expect(calls.some((c) => c.method === 'PUT' && (c.body as { name: string }).name === 'Renamed')).toBe(true);
    });

    fireEvent.click(screen.getByRole('button', { name: 'Delete' }));
    expect(calls.some((c) => c.method === 'DELETE')).toBe(false);
    fireEvent.click(screen.getByRole('button', { name: 'Confirm delete' }));
    await waitFor(() => {
      expect(calls.some((c) => c.method === 'DELETE' && c.url === '/api/templates/t1')).toBe(true);
    });
  });
});

describe('TemplatesScreen, fixing a saved layout', () => {
  it('sends a row to the paper inbox with that template loaded (BG-216)', async () => {
    install(() => json([template]));
    render(<TemplatesScreen />);

    fireEvent.click(await screen.findByRole('button', { name: 'Fix columns for My bank' }));

    expect(window.location.hash).toBe('#/papers?fix=t1');
    window.location.hash = '';
  });
});
