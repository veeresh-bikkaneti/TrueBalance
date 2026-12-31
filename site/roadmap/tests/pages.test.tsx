import { readFileSync } from 'node:fs';
import { fireEvent, render } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { parseBoard, parseReleases, type Release } from '../src/data/parseBacklog';
import type { Loaded } from '../src/data/loadSite';
import { upcoming } from '../src/data/wording';
import { rollUp } from '../src/data/features';
import { mission } from '../src/shell/useSiteData';
import { ViewProvider } from '../src/shell/shell';
import { BoardPage } from '../src/pages/board';
import { FeatureMapPage } from '../src/pages/featuremap';
import { RoadPage } from '../src/pages/road';

const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
const board = parseBoard(read('../../../docs/backlog/backlog.md'));
const releases: Release[] = parseReleases(read('../../../CHANGELOG.md')).filter((release) => release.date);

const data: Loaded = {
  board,
  boardSource: { kind: 'github', url: 'https://example.test/board', asOf: '2026-12-22', stale: false },
  releases,
  releaseSource: { kind: 'github', url: 'https://example.test/releases', asOf: '2026-12-22', stale: false },
  publication: { state: 'none' },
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

const productPurity = /\b(?:FT|BG|TD)-\d+\b|\bWave \d|\bseat\b|open source|feat\/|tb\.view/i;

const renderPage = (node: React.ReactElement) => render(<ViewProvider>{node}</ViewProvider>);
const toTech = (container: HTMLElement) =>
  fireEvent.click([...container.querySelectorAll('button')].find((button) => button.textContent === 'Tech')!);
const toProduct = (container: HTMLElement) =>
  fireEvent.click([...container.querySelectorAll('button')].find((button) => button.textContent === 'Product')!);
const text = (container: HTMLElement) => container.textContent ?? '';
const section = (container: HTMLElement, heading: string) => {
  const h2 = [...container.querySelectorAll('h2')].find((node) => node.textContent === heading);
  return h2?.nextElementSibling ?? null;
};

describe('the pages, in Product view', () => {
  it('the board and the feature map never name a ticket, wave, seat or branch', () => {
    for (const [name, page] of [['board', <BoardPage />], ['feature map', <FeatureMapPage />]] as const) {
      const { container, unmount } = renderPage(page);
      expect(container.textContent, name).not.toMatch(productPurity);
      unmount();
    }
  });

  it('the product board has one h1 and shows delivery, a summary, releases and what is next', () => {
    const { container, unmount } = renderPage(<BoardPage />);
    expect(container.querySelectorAll('h1')).toHaveLength(1);
    expect(container.querySelector('h1')?.textContent).toBe('How the project is going');
    const text = container.textContent ?? '';
    expect(text).toMatch(/\d+% of the work planned for now is done/);
    expect(text).toContain('Works today');
    expect(container.querySelector('a[href*="features/"]')).not.toBeNull();
    expect(text).toContain('Built, not yet published');
    expect(text).not.toMatch(/\d+ marked Later/);
    expect(text).not.toMatch(/\b\d+ of \d+ rows\b/);
    unmount();
  });

  it("what's next lists one card per unfinished wave, and never a finished one", () => {
    const { container, unmount } = renderPage(<BoardPage />);
    const cards = section(container, "What's next")?.querySelectorAll('.panel') ?? [];
    expect(text(container)).not.toMatch(/Wave \d/);
    expect(cards.length).toBe(upcoming(board, mission).length);
    expect(cards.length).toBeGreaterThan(0);
    unmount();
  });

  it('the feature map splits shipped from coming, and shows the still-improving lines', () => {
    const { container, unmount } = renderPage(<FeatureMapPage />);
    const text = container.textContent ?? '';
    expect(container.querySelectorAll('h1')).toHaveLength(1);
    expect(text).toContain('What works today');
    expect(text).toContain('Coming next');
    expect(text).toContain('Works today');
    // Follows the live board: the line shows exactly when a working feature has an open row.
    const improving = rollUp(mission.worksToday, board, mission.stillImproving).some((f) => f.improving.length > 0);
    expect(text.includes('Still improving:')).toBe(improving);
    expect(text).toContain(upcoming(board, mission)[0].goal);
    unmount();
  });
});

describe('the pages, in Tech view', () => {
  it('a stale pulls copy shows the fallback line instead of live stages', () => {
    const saved = data.pullSource;
    data.pullSource = { ...saved!, stale: true };
    try {
      const { container, unmount } = renderPage(<BoardPage />);
      expect(container.textContent).toContain('Live stages unavailable, showing main');
      unmount();
    } finally {
      data.pullSource = saved;
    }
  });

  it('the board names tickets and links the PR that closed each row', () => {
    const { container, unmount } = renderPage(<BoardPage />);
    toTech(container);
    // BG-251: the ticket-ID check accepts every kind the board legend defines
    // (FT- feature, BG- bug, TD- tech debt) — a run of newly closed bug rows must not
    // push the feature rows out of the newest-Done window and fail the page.
    expect(container.textContent).toMatch(/(?:FT|BG|TD)-[0-9][0-9][0-9]/);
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

  it('the tech board shows the latest release, the open PRs, the counts and the as-of stamp', () => {
    const { container, unmount } = renderPage(<BoardPage />);
    toTech(container);
    const text = container.textContent ?? '';
    expect(text).toContain(`Version ${releases[0].version}`);
    expect(text).toContain('PR 183');
    expect(text).toContain('An open change');
    expect(text).toMatch(/\d+ done · \d+ open rows on the board, as of 2026-12-22/);
    unmount();
  });

  it('the Delivered column shows the 10 newest cards, then every card on Show all', () => {
    const { container, unmount } = renderPage(<BoardPage />);
    toTech(container);
    const done = () => container.querySelector('[aria-label^="Delivered: "]')?.querySelectorAll('.card') ?? [];
    expect(done().length).toBe(10);
    const showAll = [...container.querySelectorAll('button')].find((button) => /^Show all \d+$/.test(button.textContent ?? ''));
    expect(showAll).toBeDefined();
    fireEvent.click(showAll!);
    const total = Number(container.querySelector('[aria-label^="Delivered: "]')?.getAttribute('aria-label')?.split(': ')[1]);
    expect(total).toBeGreaterThan(10);
    expect(done().length).toBe(total);
    unmount();
  });

  it('the board region scrolls inside a focusable, labelled region', () => {
    const { container, unmount } = renderPage(<BoardPage />);
    toTech(container);
    const region = container.querySelector('[role="region"][aria-label="Board columns"]');
    expect(region?.getAttribute('tabindex')).toBe('0');
    unmount();
  });
});

describe('the toggle changes every page it shows on', () => {
  it('the board and the feature map render different DOM in the two views', () => {
    for (const [name, page] of [
      ['board', <BoardPage />],
      ['feature map', <FeatureMapPage />],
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
