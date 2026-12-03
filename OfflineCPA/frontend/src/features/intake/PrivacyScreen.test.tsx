import { fireEvent, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { Route } from '../../shared/route';
import type { PrivacyCheckSummary } from './api';
import { clearRememberedUploads, rememberUploads } from './handoff';
import { PrivacyScreen } from './PrivacyScreen';

const routes: Route[] = [
  { path: '/intake', label: 'Choose a folder', order: 30, section: 'main', icon: () => null, component: () => null },
  { path: '/imports', label: 'Sort and post', order: 50, section: 'main', icon: () => null, component: () => null },
];

const tally = { found: 1, masked: 1 };
const summary: PrivacyCheckSummary = {
  files: [{
    uploadId: 'aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee',
    counts: {
      taxIds: tally,
      accountNumbers: tally,
      addresses: tally,
      phoneNumbers: tally,
      emails: tally,
    },
    preview: [{
      kind: 'Tax ID',
      last4: '6789',
      token: '[SSN ****6789 fp:abcdef0123456789]',
      line: 'Tax ID [SSN ****6789 fp:abcdef0123456789]',
    }],
  }],
  total: {
    files: 1,
    counts: {
      taxIds: tally,
      accountNumbers: tally,
      addresses: tally,
      phoneNumbers: tally,
      emails: tally,
    },
  },
};

const json = (body: unknown) => new Response(JSON.stringify(body), { status: 200 });

function stubMotion(reduced: boolean) {
  vi.stubGlobal('matchMedia', (query: string) => ({
    matches: reduced ? query.includes('reduce') : query.includes('no-preference'),
    media: query,
    addEventListener() {},
    removeEventListener() {},
    addListener() {},
    removeListener() {},
    dispatchEvent() { return false; },
    onchange: null,
  }));
}

afterEach(() => {
  vi.unstubAllGlobals();
  clearRememberedUploads();
});

describe('PrivacyScreen', () => {
  it('keeps next disabled until the tick, and shows the result with no animation when motion is reduced', async () => {
    stubMotion(true);
    rememberUploads(['aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee']);
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(json(summary)));

    render(<PrivacyScreen routes={routes} />);

    expect(await screen.findByRole('heading', { name: '5 found, 5 hidden. Here is where each one goes.' })).toBeTruthy();
    expect(document.querySelector('.intake-scan')).toBeNull();
    expect(screen.queryByRole('button', { name: 'Skip to the result' })).toBeNull();
    const next = screen.getByRole('button', { name: 'Next: sort and post' }) as HTMLButtonElement;
    expect(next.disabled).toBe(true);
    expect((screen.getByRole('button', { name: 'Something was missed? Hide it yourself' }) as HTMLButtonElement).disabled).toBe(true);
    fireEvent.click(screen.getByRole('checkbox', { name: 'I looked over what was found and hidden' }));
    expect(next.disabled).toBe(false);
  });

  it('plays the check, and skip or watch again moves between the run and the result', async () => {
    stubMotion(false);
    rememberUploads(['aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee']);
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(json(summary)));

    render(<PrivacyScreen routes={routes} />);
    fireEvent.click(screen.getByRole('button', { name: 'Start the privacy check' }));
    fireEvent.click(await screen.findByRole('button', { name: 'Skip to the result' }));

    expect(await screen.findByRole('heading', { name: '5 found, 5 hidden. Here is where each one goes.' })).toBeTruthy();
    expect(document.querySelector('.intake-scan')).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: 'Watch again' }));
    expect(await screen.findByRole('button', { name: 'Skip to the result' })).toBeTruthy();
    expect(document.querySelector('.intake-scan')).toBeTruthy();
  });
});
