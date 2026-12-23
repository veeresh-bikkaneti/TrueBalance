import { readFileSync } from 'node:fs';
import { fireEvent, render } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { parseBoard, parseReleases, type Release } from '../src/data/parseBacklog';
import type { Loaded } from '../src/data/loadSite';
import { ViewProvider } from '../src/shell/shell';
import { BoardPage } from '../src/pages/board';
import { DemosPage } from '../src/pages/demos';
import { FeatureMapPage } from '../src/pages/featuremap';
import { HomePage } from '../src/pages/home';
import { RoadPage } from '../src/pages/road';

const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
const board = parseBoard(read('../../../docs/backlog/backlog.md'));
const releases: Release[] = parseReleases(read('../../../CHANGELOG.md')).filter((release) => release.date);

const data: Loaded = {
  board,
  boardSource: { kind: 'github', url: 'https://example.test/board', asOf: '2026-12-22', stale: false },
  releases,
  releaseSource: { kind: 'github', url: 'https://example.test/releases', asOf: '2026-12-22', stale: false },
  fromGithubReleases: true,
  pulls: [
    { number: 174, title: 'The road walk', state: 'closed', merged: true, url: 'https://example.test/174', mergedAt: '2026-12-20T00:00:00Z', mergeCommitSha: '51ca11a000000000000000000000000000000000' },
    { number: 183, title: 'An open change', state: 'open', merged: false, url: 'https://example.test/183', mergedAt: null, mergeCommitSha: null },
  ],
  pullSource: { kind: 'github', url: 'https://example.test/pulls', asOf: '2026-12-22', stale: false },
};

// The pages read their data only through the shell's hook; the tests stand in for the network.
vi.mock('../src/shell/useSiteData', async (original) => ({
  ...(await original<typeof import('../src/shell/useSiteData')>()),
  useSiteData: () => ({ data, error: null }),
}));

const productPurity = /\b(?:FT|BG|TD)-\d+\b/;

const renderPage = (node: React.ReactElement) => render(<ViewProvider>{node}</ViewProvider>);
const toTech = (container: HTMLElement) =>
  fireEvent.click([...container.querySelectorAll('button')].find((button) => button.textContent === 'Tech')!);
const toProduct = (container: HTMLElement) =>
  fireEvent.click([...container.querySelectorAll('button')].find((button) => button.textContent === 'Product')!);

describe('the pages, in Product view', () => {
  it('home, board and the feature map never name a ticket', () => {
    for (const [name, page] of [['home', <HomePage />], ['board', <BoardPage />], ['feature map', <FeatureMapPage />]] as const) {
      const { container, unmount } = renderPage(page);
      expect(container.textContent, name).not.toMatch(productPurity);
      unmount();
    }
  });

  it('home shows what works today and the destination, but no release or counts', () => {
    const { container, unmount } = renderPage(<HomePage />);
    const text = container.textContent ?? '';
    expect(text).toContain('What works today');
    expect(text).toContain('Reads your bank statements');
    expect(text).toContain('Date to be set');
    expect(text).toContain('as of 2026-12-22');
    expect(text).not.toContain('Version 1.0.1');
    expect(text).not.toContain('Open pull requests');
    unmount();
  });

  it('the product board shows delivery and the Later count, but no row counts', () => {
    const { container, unmount } = renderPage(<BoardPage />);
    const text = container.textContent ?? '';
    expect(text).toMatch(/\d+% delivered/);
    expect(text).toMatch(/\d+ marked Later/);
    expect(text).not.toMatch(/\b\d+ of \d+ rows\b/);
    unmount();
  });

  it('the feature map splits shipped from coming', () => {
    const { container, unmount } = renderPage(<FeatureMapPage />);
    const text = container.textContent ?? '';
    expect(text).toContain('Shipped and nearly shipped');
    expect(text).toContain('Coming next');
    expect(text).toContain('Your CPA packet, complete');
    unmount();
  });
});

describe('the pages, in Tech view', () => {
  it('the board names tickets and links the PR that closed each row', () => {
    const { container, unmount } = renderPage(<BoardPage />);
    toTech(container);
    expect(container.textContent).toMatch(/FT-[0-9][0-9][0-9]/);
    // The merge commit lives on the backlog tab, next to the PR it belongs to.
    fireEvent.click([...container.querySelectorAll('.tabs__tab')].find((button) => button.textContent === 'Backlog')!);
    const text = container.textContent ?? '';
    expect(text).toContain('PR 174');
    expect(text).toContain('51ca11a');
    unmount();
  });

  it('the tech board charts done against open, by kind and by wave', () => {
    const { container, unmount } = renderPage(<BoardPage />);
    toTech(container);
    const text = container.textContent ?? '';
    // Every bar carries its numbers as text, so no value rests on colour alone.
    expect(text).toContain('Done and open, by kind');
    expect(text).toContain('Done and open, by wave');
    for (const label of ['Features', 'Bugs', 'Tech debt', 'Now', 'Wave 1', 'Wave 2', 'Wave 3', 'Owner decisions']) {
      expect(text, label).toContain(label);
    }
    expect(text).toMatch(/Features\d+ of \d+ done, \d+%/);
    expect(text).toMatch(/Open bugs by severity: Must \d+ · Should \d+ · Could \d+\./);
    unmount();
  });

  it('the board lists the open pull requests', () => {
    const { container, unmount } = renderPage(<BoardPage />);
    toTech(container);
    const buttons = [...container.querySelectorAll('.tabs__tab')];
    const pulls = buttons.find((button) => button.textContent === 'Pull requests')!;
    fireEvent.click(pulls);
    expect(container.textContent).toContain('An open change');
    unmount();
  });

  it('the feature map names the tickets behind each feature', () => {
    const { container, unmount } = renderPage(<FeatureMapPage />);
    toTech(container);
    expect(container.textContent).toMatch(/FT-008/);
    unmount();
  });

  it('home tech shows the latest release, the open PRs, the counts and the as-of stamp', () => {
    const { container, unmount } = renderPage(<HomePage />);
    toTech(container);
    const text = container.textContent ?? '';
    expect(text).toContain('The build right now');
    expect(text).toContain('Version 1.0.1');
    expect(text).toContain('PR 183');
    expect(text).toContain('An open change');
    expect(text).toMatch(/\d+ done · \d+ open rows on the board, as of 2026-12-22/);
    expect(text).not.toContain('What works today');
    unmount();
  });
});

describe('the toggle changes every page it shows on', () => {
  it('home, board, the feature map and the roadmap render different DOM in the two views', () => {
    for (const [name, page] of [
      ['home', <HomePage />],
      ['board', <BoardPage />],
      ['feature map', <FeatureMapPage />],
      ['roadmap', <RoadPage />],
    ] as const) {
      const { container, unmount } = renderPage(page);
      // The toggle remembers the last view in localStorage, and where storage works (Node 20,
      // CI) it persists across the tests in this file, so a fresh mount may already read Tech.
      // Press Product first: the Tech click below must start from a known view on every Node.
      toProduct(container);
      const before = container.innerHTML;
      toTech(container);
      expect(container.innerHTML, name).not.toBe(before);
      // The click reaches setTech only when the toggle reports the new view, not just new markup.
      const tech = [...container.querySelectorAll('button')].find((button) => button.textContent === 'Tech')!;
      expect(tech.getAttribute('aria-pressed'), name).toBe('true');
      unmount();
    }
  });

  it('the screens page hides the toggle instead of leaving it inert', () => {
    const { container, unmount } = renderPage(<DemosPage />);
    const labels = [...container.querySelectorAll('button')].map((button) => button.textContent);
    expect(labels).not.toContain('Tech');
    expect(labels).not.toContain('Product');
    unmount();
  });

  it('reduced motion renders the still finish card, never the scene, so no confetti plays', () => {
    // Pretend WebGL is available, so only the reduced-motion ask can explain the fallback.
    const getContext = HTMLCanvasElement.prototype.getContext;
    HTMLCanvasElement.prototype.getContext = (() => ({})) as unknown as typeof getContext;
    const matchMedia = window.matchMedia;
    window.matchMedia = ((query: string) => ({
      matches: /reduced-motion/.test(query),
      media: query,
      onchange: null,
      addListener() {},
      removeListener() {},
      addEventListener() {},
      removeEventListener() {},
      dispatchEvent: () => false,
    })) as unknown as typeof window.matchMedia;
    try {
      const { container, unmount } = renderPage(<RoadPage />);
      expect(container.querySelector('.stage')).toBeNull();
      const flat = container.querySelector('.flat');
      expect(flat).not.toBeNull();
      expect(flat?.textContent).toContain('Date to be set');
      unmount();
    } finally {
      HTMLCanvasElement.prototype.getContext = getContext;
      window.matchMedia = matchMedia;
    }
  });
});
