import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { Route } from '../../shared/route';
import { resetVaultStatusForTests } from '../../shared/vaultStatus';
import { VaultScreen } from './VaultScreen';

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

const folder: Route = {
  path: '/folder',
  label: 'Choose a folder',
  order: 30,
  section: 'main', icon: () => null,
  component: () => null,
};

function memoryStorage(): Storage {
  const items = new Map<string, string>();
  return {
    get length() {
      return items.size;
    },
    clear() {
      items.clear();
    },
    getItem(key: string) {
      return items.get(key) ?? null;
    },
    key(index: number) {
      return [...items.keys()][index] ?? null;
    },
    removeItem(key: string) {
      items.delete(key);
    },
    setItem(key: string, value: string) {
      items.set(key, value);
    },
  };
}

function storedText(): string {
  const bits: string[] = [];
  for (const bin of [localStorage, sessionStorage]) {
    for (let i = 0; i < bin.length; i += 1) {
      const key = bin.key(i);
      if (key) bits.push(key, bin.getItem(key) ?? '');
    }
  }
  return bits.join('\n');
}

beforeEach(() => {
  resetVaultStatusForTests();
  vi.stubGlobal('localStorage', memoryStorage());
  vi.stubGlobal('sessionStorage', memoryStorage());
  window.location.hash = '#/vault';
});

afterEach(() => {
  vi.unstubAllGlobals();
  resetVaultStatusForTests();
});

describe('VaultScreen', () => {
  it('clears the passphrase fields after a setup call', async () => {
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      if (String(url).endsWith('/vault/status')) return json({ created: false, unlocked: false });
      return json({ error: 'Use a passphrase of at least 12 characters.' }, 400);
    }));

    render(<VaultScreen routes={[]} />);
    expect(await screen.findByRole('heading', { name: 'Lock your books with a passphrase' })).toBeTruthy();
    fireEvent.change(screen.getByLabelText('Passphrase'), { target: { value: 'twelve chars!' } });
    fireEvent.change(screen.getByLabelText('Type it again'), { target: { value: 'twelve chars!' } });
    fireEvent.click(screen.getByRole('button', { name: 'Lock my books with this' }));

    await waitFor(() => expect(screen.getByRole('alert').textContent).toContain('at least 12'));
    expect((screen.getByLabelText('Passphrase') as HTMLInputElement).value).toBe('');
    expect((screen.getByLabelText('Type it again') as HTMLInputElement).value).toBe('');
  });

  it('counts down and enables the button only when the wait ends', async () => {
    const slow = "That didn't match. After 3 wrong tries, each try waits longer. Try again in 0:02.";
    vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
      if (String(url).endsWith('/vault/status')) return json({ created: true, unlocked: false });
      if (String(url).endsWith('/vault/unlock') && init?.method === 'POST') return json({ error: slow }, 429);
      return json({});
    }));

    render(<VaultScreen routes={[]} />);
    expect(await screen.findByRole('heading', { name: 'Your books are locked' })).toBeTruthy();
    fireEvent.change(screen.getByLabelText('Passphrase'), { target: { value: 'twelve chars!' } });
    fireEvent.click(screen.getByRole('button', { name: 'Open my books' }));

    expect(await screen.findByText(slow)).toBeTruthy();
    expect((screen.getByRole('button', { name: 'Open my books' }) as HTMLButtonElement).disabled).toBe(true);
    expect((screen.getByLabelText('Passphrase') as HTMLInputElement).value).toBe('');

    await waitFor(() => {
      expect((screen.getByRole('button', { name: 'Open my books' }) as HTMLButtonElement).disabled).toBe(false);
    }, { timeout: 4000 });
    expect(screen.queryByText(/Try again in/)).toBeNull();
  });

  it('hides the recovery code after the tick and keeps it out of storage', async () => {
    const code = 'abcd efgh ijkl mnop qrst uvwx yzab cdef';
    vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
      if (String(url).endsWith('/vault/status')) return json({ created: true, unlocked: true });
      if (String(url).endsWith('/vault/recovery-code') && init?.method === 'POST') return json({ recoveryCode: code });
      if (String(url).endsWith('/vault/change-passphrase') && init?.method === 'POST') return json({ changed: true });
      return json({});
    }));

    render(<VaultScreen routes={[]} />);
    expect(await screen.findByRole('heading', { name: 'Your books are open' })).toBeTruthy();
    expect(screen.getByRole('link', { name: 'Next: choose a folder' }).getAttribute('href')).toBe('#/folder');

    fireEvent.change(screen.getByLabelText('Current'), { target: { value: 'twelve chars!' } });
    fireEvent.change(screen.getByLabelText('New'), { target: { value: 'thirteen chars!' } });
    fireEvent.change(screen.getByLabelText('Type it again'), { target: { value: 'thirteen chars!' } });
    fireEvent.click(screen.getByRole('button', { name: 'Change it' }));
    await waitFor(() => expect((screen.getByLabelText('Current') as HTMLInputElement).value).toBe(''));
    expect((screen.getByLabelText('New') as HTMLInputElement).value).toBe('');
    expect((screen.getByLabelText('Type it again') as HTMLInputElement).value).toBe('');

    fireEvent.change(screen.getByLabelText('Your passphrase'), { target: { value: 'thirteen chars!' } });
    fireEvent.click(screen.getByRole('button', { name: 'Make a recovery code' }));
    expect(await screen.findByText(code)).toBeTruthy();
    expect(storedText()).not.toContain(code);
    expect(window.location.href).not.toContain(code);
    expect((screen.getByRole('button', { name: 'Hide the code' }) as HTMLButtonElement).disabled).toBe(true);

    fireEvent.click(screen.getByLabelText('I wrote it down'));
    expect((screen.getByRole('button', { name: 'Hide the code' }) as HTMLButtonElement).disabled).toBe(false);
    fireEvent.click(screen.getByRole('button', { name: 'Hide the code' }));
    await waitFor(() => expect(screen.queryByText(code)).toBeNull());
    expect(storedText()).not.toContain(code);
    expect(screen.getByText('Passphrases and codes are never stored, logged or put in the address bar')).toBeTruthy();
  });

  it('links next to the step 3 route when one exists', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => json({ created: true, unlocked: true })));
    render(<VaultScreen routes={[folder]} />);
    expect(await screen.findByRole('link', { name: 'Next: choose a folder' })).toBeTruthy();
    expect(screen.getByRole('link', { name: 'Next: choose a folder' }).getAttribute('href')).toBe('#/folder');
  });

  it('counts its step from the route list instead of typed text', async () => {
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      if (String(url).endsWith('/vault/status')) return json({ created: false, unlocked: false });
      return json({});
    }));
    // BG-130: the two screens the setup wizard walks, and only those are numbered.
    const routes: Route[] = [
      { path: '/setup', label: 'Set up books', order: 100, section: 'setup', wizard: true },
      { path: '/vault', label: 'Lock and privacy', order: 200, section: 'setup', wizard: true },
    ] as Route[];

    render(<VaultScreen routes={routes} />);
    expect(await screen.findByText('Step 2 of 2')).toBeTruthy();
  });
});
