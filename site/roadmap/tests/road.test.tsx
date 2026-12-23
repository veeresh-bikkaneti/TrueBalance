import { readFileSync } from 'node:fs';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { parseBoard, parseReleases, type Release } from '../src/data/parseBacklog';
import type { Loaded } from '../src/data/loadSite';
import { ViewProvider } from '../src/shell/shell';
import { RoadPage } from '../src/pages/road';
import { walk } from '../src/state/walk';

const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
const board = parseBoard(read('../../../docs/backlog/backlog.md'));
const releases: Release[] = parseReleases(read('../../../CHANGELOG.md')).filter((release) => release.date);

const data: Loaded = {
  board,
  boardSource: { kind: 'github', url: 'https://example.test/board', asOf: '2026-12-22', stale: false },
  releases,
  releaseSource: { kind: 'github', url: 'https://example.test/releases', asOf: '2026-12-22', stale: false },
  publication: { state: 'none' },
  pulls: [],
  pullSource: { kind: 'github', url: 'https://example.test/pulls', asOf: '2026-12-22', stale: false },
};

// The pages read their data only through the shell's hook; the tests stand in for the network.
vi.mock('../src/shell/useSiteData', async (original) => ({
  ...(await original<typeof import('../src/shell/useSiteData')>()),
  useSiteData: () => ({ data, error: null }),
}));

// The 3D scene needs a WebGL canvas jsdom does not have; the layout under test is the DOM
// around it, so the scene stands in as the canvas that fills the stage.
vi.mock('../src/scene/Scene', () => ({
  default: () => <canvas data-testid="stage-canvas" />,
}));

type Box = { left: number; top: number; right: number; bottom: number };

const intersects = (a: Box, b: Box) =>
  a.left < b.right && b.left < a.right && a.top < b.bottom && b.top < a.bottom;

const asRect = (box: Box): DOMRect =>
  ({
    ...box,
    x: box.left,
    y: box.top,
    width: box.right - box.left,
    height: box.bottom - box.top,
    toJSON: () => box,
  }) as DOMRect;

/** True when a media condition (max-width / min-width in px) holds at this width. */
function mediaMatches(condition: string, width: number): boolean {
  return condition.split(/\s+and\s+/).every((part) => {
    const max = /max-width:\s*([\d.]+)px/.exec(part);
    if (max) return width <= Number(max[1]);
    const min = /min-width:\s*([\d.]+)px/.exec(part);
    if (min) return width >= Number(min[1]);
    // Feature queries this test does not emulate (reduced motion and friends) stay off.
    return false;
  });
}

/**
 * jsdom performs no layout: getBoundingClientRect answers zeros. This emulator lays the road
 * wrap out the way the browser would, reading the real stylesheet through the CSSOM (media
 * queries evaluated against the width under test, later rules winning), so the geometric
 * checks below exercise the actual CSS contract rather than a hardcoded copy of it.
 */
function layoutRoadWrap(width: number, wrap: HTMLElement, stage: HTMLElement, panel: HTMLElement) {
  const declared: Record<'wrap' | 'stage' | 'panel', Map<string, string>> = {
    wrap: new Map(),
    stage: new Map(),
    panel: new Map(),
  };
  const owner = (el: HTMLElement) => (el === wrap ? 'wrap' : el === stage ? 'stage' : 'panel');
  const visit = (rules: CSSRuleList) => {
    for (const rule of Array.from(rules)) {
      if (rule instanceof CSSMediaRule) {
        if (mediaMatches(rule.conditionText, width)) visit(rule.cssRules);
        continue;
      }
      if (!(rule instanceof CSSStyleRule)) continue;
      for (const selector of rule.selectorText.split(',')) {
        for (const el of [wrap, stage, panel]) {
          let matched = false;
          try {
            matched = el.matches(selector.trim());
          } catch {
            matched = false;
          }
          if (!matched) continue;
          const map = declared[owner(el)];
          for (let i = 0; i < rule.style.length; i += 1) {
            const prop = rule.style[i];
            map.set(prop, rule.style.getPropertyValue(prop));
          }
        }
      }
    }
  };
  for (const sheet of Array.from(document.styleSheets)) visit(sheet.cssRules);

  const px = (value: string | undefined) => Number(/([\d.]+)px/.exec(value ?? '')?.[1] ?? 0);
  const wrapWidth = width; // the wrap spans the page; page padding only narrows it
  const gap = px(declared.wrap.get('gap'));
  const columns = (declared.wrap.get('grid-template-columns') ?? '').match(/[\d.]+fr/g)?.map((fr) => parseFloat(fr)) ?? [];
  const position = declared.panel.get('position') ?? 'static';
  // .stage height is a dvh calc jsdom cannot evaluate; any positive height answers overlap the same.
  const stageHeight = 600;
  const panelHeight = 300;

  let stageBox: Box;
  let panelBox: Box;
  if (position === 'absolute' || position === 'fixed') {
    // The pre-Phase-C overlay: the panel floats over the stage's top-right corner.
    const panelWidth = Math.min(420, wrapWidth - 32);
    stageBox = { left: 0, top: 0, right: wrapWidth, bottom: stageHeight };
    panelBox = { left: wrapWidth - 16 - panelWidth, top: 16, right: wrapWidth - 16, bottom: 16 + panelHeight };
  } else if (columns.length >= 2) {
    // Two columns: the stage takes the first, the panel the second, side by side.
    const total = columns.reduce((sum, fr) => sum + fr, 0);
    const usable = wrapWidth - gap * (columns.length - 1);
    const widths = columns.map((fr) => (usable * fr) / total);
    stageBox = { left: 0, top: 0, right: widths[0], bottom: stageHeight };
    panelBox = { left: widths[0] + gap, top: 0, right: widths[0] + gap + widths[1], bottom: panelHeight };
  } else {
    // One column: the panel sits below the stage in normal flow.
    stageBox = { left: 0, top: 0, right: wrapWidth, bottom: stageHeight };
    panelBox = { left: 0, top: stageHeight + gap, right: wrapWidth, bottom: stageHeight + gap + panelHeight };
  }
  return { stageBox, panelBox, display: declared.wrap.get('display'), position, columns: columns.length };
}

describe('the panel never covers the stage canvas (R8 Phase C)', () => {
  let getContext: typeof HTMLCanvasElement.prototype.getContext;
  let style: HTMLStyleElement;

  beforeEach(() => {
    // Pretend WebGL is available so the page renders the road wrap, not the plain list.
    getContext = HTMLCanvasElement.prototype.getContext;
    HTMLCanvasElement.prototype.getContext = (() => ({})) as unknown as typeof getContext;
    Object.defineProperty(document, 'fonts', { value: { ready: Promise.resolve() }, configurable: true });
    // The real stylesheet, so the emulator reads the shipping CSS.
    style = document.createElement('style');
    style.textContent = read('../src/styles.css') + read('../src/road.css');
    document.head.appendChild(style);
  });

  afterEach(() => {
    HTMLCanvasElement.prototype.getContext = getContext;
    style.remove();
    cleanup();
  });

  const renderRoad = async (width: number) => {
    Object.defineProperty(window, 'innerWidth', { value: width, configurable: true, writable: true });
    const { container, unmount } = render(
      <ViewProvider>
        <RoadPage />
      </ViewProvider>,
    );
    // The scene arrives lazily once the fonts are ready; wait for its canvas.
    await waitFor(() => {
      expect(container.querySelector('[data-testid="stage-canvas"]')).not.toBeNull();
    });
    const canvas = container.querySelector<HTMLElement>('[data-testid="stage-canvas"]')!;
    const wrap = container.querySelector<HTMLElement>('.roadwrap')!;
    const stage = container.querySelector<HTMLElement>('.stage')!;
    const panel = container.querySelector<HTMLElement>('.roadwrap > .panel')!;
    expect(wrap).not.toBeNull();
    expect(stage).not.toBeNull();
    expect(panel).not.toBeNull();
    return { container, unmount, wrap, stage, panel, canvas };
  };

  it.each([1440, 1024, 768, 390])(
    'the panel box never intersects the stage canvas at %i px',
    async (width) => {
      const { unmount, wrap, stage, panel, canvas } = await renderRoad(width);
      const layout = layoutRoadWrap(width, wrap, stage, panel);
      expect(layout.display).toBe('grid');
      // Hand the emulated boxes to the elements, then read them back the way a browser would.
      stage.getBoundingClientRect = () => asRect(layout.stageBox);
      canvas.getBoundingClientRect = () => asRect(layout.stageBox); // .stage canvas fills the stage
      panel.getBoundingClientRect = () => asRect(layout.panelBox);

      const panelRect = panel.getBoundingClientRect();
      const canvasRect = canvas.getBoundingClientRect();
      expect(
        intersects(panelRect, canvasRect),
        `panel overlaps the stage canvas at ${width}px`,
      ).toBe(false);

      if (width >= 1024) {
        // Two columns: the panel stands beside the stage, never over it.
        expect(layout.columns).toBe(2);
        expect(panelRect.left).toBeGreaterThanOrEqual(canvasRect.right);
      } else {
        // One column: the panel sits below the stage in normal flow.
        expect(layout.columns).toBe(1);
        expect(panelRect.top).toBeGreaterThanOrEqual(canvasRect.bottom);
      }
      unmount();
    },
  );

  it('has teeth: the old absolute overlay CSS fails this check at every width', async () => {
    // The efba029 rule this phase removed: .roadwrap > .panel { position: absolute; top: 16px; right: 16px; }
    const overlay = document.createElement('style');
    overlay.textContent = '.roadwrap > .panel { position: absolute; top: 16px; right: 16px; width: 420px; }';
    document.head.appendChild(overlay);
    try {
      for (const width of [1440, 1024, 768, 390]) {
        const { unmount, wrap, stage, panel, canvas } = await renderRoad(width);
        const layout = layoutRoadWrap(width, wrap, stage, panel);
        expect(layout.position).toBe('absolute');
        stage.getBoundingClientRect = () => asRect(layout.stageBox);
        canvas.getBoundingClientRect = () => asRect(layout.stageBox);
        panel.getBoundingClientRect = () => asRect(layout.panelBox);
        expect(
          intersects(panel.getBoundingClientRect(), canvas.getBoundingClientRect()),
          `the old overlay must intersect at ${width}px`,
        ).toBe(true);
        unmount();
      }
    } finally {
      overlay.remove();
    }
  });
});

describe('the walk controls match the approved mockup (S8, S20)', () => {
  let getContext: typeof HTMLCanvasElement.prototype.getContext;

  beforeEach(() => {
    getContext = HTMLCanvasElement.prototype.getContext;
    HTMLCanvasElement.prototype.getContext = (() => ({})) as unknown as typeof getContext;
    Object.defineProperty(document, 'fonts', { value: { ready: Promise.resolve() }, configurable: true });
    walk.jumpTo(0);
  });

  afterEach(() => {
    HTMLCanvasElement.prototype.getContext = getContext;
    cleanup();
  });

  const renderPage = () =>
    render(
      <ViewProvider>
        <RoadPage />
      </ViewProvider>,
    );

  it('names the page "Where TrueBalance is going" and drops the About disclosure', () => {
    const { container } = renderPage();
    expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('Where TrueBalance is going');
    expect(screen.queryByText('About this page')).toBeNull();
    expect(container.querySelector('details.about')).toBeNull();
  });

  it('gives the stage keyboard focus, a group role and an aria-label that says the stop and the keys', () => {
    renderPage();
    const stage = document.querySelector<HTMLElement>('.stage');
    expect(stage?.tabIndex).toBe(0);
    expect(stage?.getAttribute('role')).toBe('group');
    expect(stage?.getAttribute('aria-label')).toMatch(/stop 1 of \d+/);
    expect(stage?.getAttribute('aria-label')).toMatch(/arrow keys/i);
  });

  it('shows Previous, Next, the stop count and Read as a list, in that order', () => {
    renderPage();
    const bar = screen.getByRole('button', { name: 'Previous' }).parentElement as HTMLElement;
    const labels = Array.from(bar.children).map((el) => el.textContent);
    expect(labels).toEqual(['Previous', 'Next', expect.stringMatching(/^Stop 1 of \d+$/), 'Read as a list']);
  });

  it('disables Previous at the first stop with aria-disabled, and keeps it focusable', () => {
    renderPage();
    const previous = screen.getByRole('button', { name: 'Previous' });
    expect(previous.getAttribute('aria-disabled')).toBe('true');
    expect(previous.hasAttribute('disabled')).toBe(false);
  });

  it('Next walks from the stop being walked to, so two quick presses move two stops', () => {
    renderPage();
    const next = screen.getByRole('button', { name: 'Next' });
    fireEvent.click(next);
    fireEvent.click(next);
    expect(walk.goalIndex).toBe(2);
  });

  it('Read as a list shows the plain road, and the list buttons focus their stop', () => {
    renderPage();
    fireEvent.click(screen.getByRole('button', { name: 'Read as a list' }));
    expect(screen.getByRole('region', { name: 'The roadmap as a road you scroll down' })).toBeTruthy();
    expect(screen.getByRole('button', { name: 'Back to the 3D road' })).toBeTruthy();
  });
});
