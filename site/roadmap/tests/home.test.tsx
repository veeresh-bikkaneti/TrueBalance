import { readFileSync } from 'node:fs';
import { render } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { parseBoard, type Release } from '../src/data/parseBacklog';
import type { Loaded, Publication } from '../src/data/loadSite';
import { ViewProvider } from '../src/shell/shell';
import { HomePage } from '../src/pages/home';

const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
const board = parseBoard(read('../../../docs/backlog/backlog.md'));
const releases: Release[] = [{ version: '1.0.1', date: '2026-12-20', published: true }];

const source = { kind: 'github' as const, url: 'https://example.test', asOf: '2026-12-22', stale: false };

/** What the shell's hook answers; each test sets it before it renders the page. */
let state: { data: Loaded | null; error: string | null } = { data: null, error: null };

vi.mock('../src/shell/useSiteData', async (original) => ({
  ...(await original<typeof import('../src/shell/useSiteData')>()),
  useSiteData: () => state,
}));

const withPublication = (publication: Publication): Loaded => ({
  board,
  boardSource: source,
  releases,
  releaseSource: source,
  publication,
  pulls: [],
  pullSource: null,
});

const renderHome = () => render(<ViewProvider><HomePage /></ViewProvider>);

afterEach(() => {
  state = { data: null, error: null };
  localStorage.clear();
});

describe('home: the download action follows the publication state', () => {
  it('published: Download for Windows goes to the release, with a See the screens link', () => {
    state = {
      data: withPublication({ state: 'published', url: 'https://github.com/example/TrueBalance/releases/tag/v1.0.1', version: '1.0.1' }),
      error: null,
    };
    const { container, unmount } = renderHome();
    const download = [...container.querySelectorAll('a')].find((a) => a.textContent === 'Download for Windows');
    expect(download?.getAttribute('href')).toBe('https://github.com/example/TrueBalance/releases/tag/v1.0.1');
    expect([...container.querySelectorAll('a')].some((a) => a.textContent === 'See the screens')).toBe(true);
    unmount();
  });

  it('none: See the screens is the button, and plain text says the download opens soon', () => {
    state = { data: withPublication({ state: 'none' }), error: null };
    const { container, unmount } = renderHome();
    const text = container.textContent ?? '';
    expect(text).toContain('Download opens soon');
    expect(text).not.toContain('Download for Windows');
    expect(text).not.toContain('Released');
    expect(container.querySelector('a.btn')?.getAttribute('href')).toMatch(/(^|\/)screens\/$/);
    unmount();
  });

  it('unknown: See the screens, and a link to the releases page', () => {
    state = { data: withPublication({ state: 'unknown' }), error: null };
    const { container, unmount } = renderHome();
    const releasesLink = [...container.querySelectorAll('a')].find((a) => a.textContent === 'Open the releases page');
    expect(releasesLink?.getAttribute('href')).toBe('https://github.com/veeresh-bikkaneti/TrueBalance/releases');
    expect(container.textContent).not.toContain('Download for Windows');
    unmount();
  });

  it('loading: See the screens alone, and no download text yet', () => {
    const { container, unmount } = renderHome();
    expect(container.textContent).toContain('See the screens');
    expect(container.textContent).not.toContain('Download for Windows');
    expect(container.textContent).not.toContain('Open the releases page');
    unmount();
  });
});

describe('home: renders fully with no data', () => {
  it('shows the mission, the promises and the trust table when every fetch failed', () => {
    state = { data: null, error: 'every request failed' };
    const { container, unmount } = renderHome();
    const text = container.textContent ?? '';
    expect(container.querySelector('h1')?.textContent).toBe('Books that balance, on your own PC');
    expect(text).toContain('Your books stay in one folder on your PC.');
    expect(text).toContain('No AI reads your data.');
    expect(text).toContain('Keep your recovery code');
    expect(text).toContain('Open the releases page');
    unmount();
  });

  it('has exactly one h1 and no about collapsibles', () => {
    state = { data: withPublication({ state: 'none' }), error: null };
    const { container, unmount } = renderHome();
    expect(container.querySelectorAll('h1')).toHaveLength(1);
    expect(container.querySelector('details')).toBeNull();
    unmount();
  });
});

describe('home: one version, whatever the stored view', () => {
  it('a stored Tech view does not change the home page', () => {
    state = { data: withPublication({ state: 'none' }), error: null };
    const product = renderHome();
    const before = product.container.innerHTML;
    product.unmount();
    localStorage.setItem('tb.view', 'tech');
    const tech = renderHome();
    expect(tech.container.innerHTML).toBe(before);
    expect(tech.container.textContent).not.toMatch(/Open pull requests|Board counts|The build right now/);
    tech.unmount();
  });
});
