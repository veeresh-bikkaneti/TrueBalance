import { fireEvent, render, screen, waitFor } from '@testing-library/react';

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import App from './App';

import { resetVaultStatusForTests } from './shared/vaultStatus';

/**
 * W1 item 1, at the level a person meets it: a fresh install walks from the Books step to
 * the unlock screen and sets the passphrase, using only what is on the screen. No vault
 * store is written from the test and no route is set up for the person.
 */

const kinds = [
  {
    kind: 'household',
    label: 'Household',
    description: 'Budget and spending. No tax-form mapping.',
    taxYears: [2026],
  },
  {
    kind: 'sole-proprietor',
    label: 'Sole proprietor',
    description: 'Maps to Schedule C.',
    taxYears: [2025, 2026],
  },
];

interface ServerState {
  created: boolean;
  unlocked: boolean;
  setUp: boolean;
  businessName: string;
}

let server: ServerState;

const json = (body: unknown) => new Response(JSON.stringify(body), { status: 200 });

function bookSettings() {
  return {
    kinds,
    current: server.setUp
      ? {
          kind: 'household',
          chartName: 'Household chart',
          accountCount: 24,
          taxYear: 2026,
          taxFormMap: null,
          businessName: server.businessName,
        }
      : null,
  };
}

beforeEach(() => {
  resetVaultStatusForTests();
  window.location.hash = '';
  server = { created: false, unlocked: false, setUp: false, businessName: '' };
  vi.stubGlobal(
    'fetch',
    vi.fn().mockImplementation(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      const method = init?.method ?? 'GET';
      if (url.endsWith('/vault/status')) {
        return json({ created: server.created, unlocked: server.unlocked, rollbackIncomplete: false });
      }
      if (url.endsWith('/books/settings')) return json(bookSettings());
      if (url.endsWith('/books/setup') && method === 'POST') {
        const body = JSON.parse(String(init?.body ?? '{}')) as { businessName?: string };
        server.setUp = true;
        server.businessName = body.businessName ?? '';
        return json({ kind: 'household', accountsAdded: 24 });
      }
      if (url.endsWith('/vault/setup') && method === 'POST') {
        server.created = true;
        server.unlocked = true;
        return json({ created: true, unlocked: true });
      }
      return json({});
    }),
  );
});

afterEach(() => {
  vi.unstubAllGlobals();
  resetVaultStatusForTests();
  window.location.hash = '';
});

describe('fresh setup', () => {
  it('walks from the Books step to the unlock screen and sets the passphrase', async () => {
    render(<App />);

    // The guard opens a fresh install on the Books step.
    await waitFor(() => expect(window.location.hash).toBe('#/setup'));

    // The business name the approved mockup shows is asked for, and only optionally.
    const name = await screen.findByLabelText('Business name');
    fireEvent.change(name, { target: { value: 'Example Studio' } });

    fireEvent.click(screen.getByRole('button', { name: 'Set up books' }));

    // Setup is one path: the same flow carries on to the passphrase, it does not stop here.
    // BG-210: the Continue control is a real button, so role-based and keyboard navigation reach
    // the last setup step. jsdom does not run a native button's Enter activation, so the test walks
    // to the button by keyboard focus and then activates it.
    const cont = await screen.findByRole('button', { name: /Continue: Lock and privacy/ });
    expect(screen.queryByRole('link', { name: /Continue: Lock and privacy/ })).toBeNull();
    cont.focus();
    expect(document.activeElement).toBe(cont);
    fireEvent.click(cont);

    await waitFor(() => expect(window.location.hash).toBe('#/vault'));
    expect(await screen.findByRole('heading', { name: 'Lock your books with a passphrase' })).toBeTruthy();

    fireEvent.change(screen.getByLabelText('Passphrase'), { target: { value: 'a long enough passphrase' } });
    fireEvent.change(screen.getByLabelText('Type it again'), { target: { value: 'a long enough passphrase' } });
    fireEvent.click(screen.getByRole('button', { name: 'Lock my books with this' }));

    // The end of setup: the books are open and the recovery code can be written down.
    expect(await screen.findByRole('heading', { name: 'Your books are open' })).toBeTruthy();
    expect(screen.getByRole('heading', { name: 'Recovery code' })).toBeTruthy();
  });

  it('keeps the unlock screen reachable while the books exist but are not locked yet', async () => {
    // Setup wrote the books but the passphrase step was closed halfway.
    server.setUp = true;

    render(<App />);
    await waitFor(() => expect(window.location.hash).toBe('#/setup'));

    window.location.hash = '#/vault';
    window.dispatchEvent(new HashChangeEvent('hashchange'));

    await waitFor(() => expect(window.location.hash).toBe('#/vault'));
    expect(await screen.findByRole('heading', { name: 'Lock your books with a passphrase' })).toBeTruthy();
  });
});
