import { readFileSync } from 'node:fs';
import { render } from '@testing-library/react';
import { beforeAll, describe, expect, it, vi } from 'vitest';
import { parseBoard } from '../src/data/parseBacklog';
import type { Loaded } from '../src/data/loadSite';
import { DemosPage } from '../src/pages/demos';

const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
const board = parseBoard(read('../../../docs/backlog/backlog.md'));
const source = { kind: 'github' as const, url: 'https://example.test', asOf: '2026-12-22', stale: false };
const data: Loaded = {
  board,
  boardSource: source,
  releases: [],
  releaseSource: source,
  publication: { state: 'none' },
  pulls: [],
  pullSource: null,
};

vi.mock('../src/shell/useSiteData', async (original) => ({
  ...(await original<typeof import('../src/shell/useSiteData')>()),
  useSiteData: () => ({ data, error: null }),
}));

// The screens page lives one folder down, so its links start with '../'.
beforeAll(() => {
  document.documentElement.dataset.root = '../';
});

describe('the screens page', () => {
  it('has one h1, a caption once, and the four app captures with real alt text', () => {
    const { container, unmount } = render(<DemosPage />);
    expect(container.querySelectorAll('h1')).toHaveLength(1);
    expect(container.querySelector('h1')?.textContent).toBe('See what each screen helps you do');
    const caption = 'From the current build, with example data. Some screens arrive with the next version.';
    expect(container.textContent?.split(caption)).toHaveLength(2);
    const captures = [...container.querySelectorAll('img[src^="../shots/"]:not([src*="demo-"])')];
    expect(captures.map((img) => img.getAttribute('src'))).toEqual([
      '../shots/reconcile-worksheet.webp',
      '../shots/cash-flow.webp',
      '../shots/reconcile-undone.webp',
      '../shots/purge-refusal.webp',
    ]);
    for (const img of captures) expect(img.getAttribute('alt')?.length ?? 0).toBeGreaterThan(40);
    unmount();
  });

  it('lists each approved drawing as a link to its demo, with a large preview', () => {
    const { container, unmount } = render(<DemosPage />);
    const links = [...container.querySelectorAll('a')].filter((a) => a.getAttribute('href')?.includes('demo/'));
    expect(links).toHaveLength(board.demos.length);
    for (const demo of board.demos) {
      const name = demo.page.replace(/^demo\//, '').replace(/\.html$/, '');
      const link = links.find((a) => a.getAttribute('href') === `../${demo.page}`);
      expect(link, demo.page).toBeDefined();
      expect(link?.querySelector(`img[src="../shots/demo-${name}.webp"]`), demo.page).not.toBeNull();
    }
    expect(container.textContent).toContain('drawings we approved before building');
    unmount();
  });

  it('shows no ticket IDs, no arrows, no toggle and no all-caps label', () => {
    const { container, unmount } = render(<DemosPage />);
    const text = container.textContent ?? '';
    expect(text).not.toMatch(/\b(?:FT|BG|TD)-\d+\b/);
    expect(text).not.toContain('→');
    expect(text).not.toMatch(/Story map/);
    expect([...container.querySelectorAll('button')].map((b) => b.textContent)).not.toContain('Tech');
    unmount();
  });
});
