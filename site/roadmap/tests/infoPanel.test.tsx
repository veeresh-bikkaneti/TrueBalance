import { readFileSync } from 'node:fs';
import { render } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import mission from '../src/content/mission.json';
import { parseBoard, parseReleases } from '../src/data/parseBacklog';
import { buildStops, type Mission } from '../src/data/stops';
import { InfoPanel } from '../src/ui/InfoPanel';

const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
const board = parseBoard(read('../../../docs/backlog/backlog.md'));
const releases = parseReleases(read('../../../CHANGELOG.md'));
const stops = buildStops(board, mission as Mission, releases, new Date('2026-12-22T00:00:00Z'));

// R8 Phase C gate 3: the Product panel never reads like a plan note.
const planNote = /\b(TD|BG|FT)-\d+|tickets done|mockup|chunk|owner's OK/i;

describe('the product panel never reads like a plan note (R8 Phase C)', () => {
  it('has no ticket id, tickets-done count, mockup, chunk or owner OK wording at any stop', () => {
    for (const stop of stops) {
      const { container, unmount } = render(<InfoPanel stop={stop} tech={false} />);
      expect(container.textContent, `stop ${stop.id}`).not.toMatch(planNote);
      unmount();
    }
  });

  it('shows the eyebrow, title and body in Product view, with no drawn thumbnail and no ticket plates', () => {
    const today = stops.find((stop) => stop.kind === 'today')!;
    const { container } = render(<InfoPanel stop={today} tech={false} />);
    expect(container.querySelector('.panel__eyebrow')?.textContent).toBe(today.eyebrow);
    expect(container.querySelector('.panel__title')?.textContent).toBe(today.title);
    expect(container.querySelector('.panel__body')?.textContent).toBe(today.body);
    expect(container.querySelector('.thumb')).toBeNull();
    expect(container.querySelector('.panel__tickets')).toBeNull();
  });

  it('shows the release line from releaseLine, and the still-improving list when a feature has one', () => {
    const milestone = stops.find((stop) => stop.kind === 'milestone' && stop.releaseLine)!;
    const { container } = render(<InfoPanel stop={milestone} tech={false} />);
    expect(container.querySelector('.panel__date')?.textContent).toBe(milestone.releaseLine);
    const improving = { ...stops.find((stop) => stop.kind === 'today')!, improving: ['bank imports', 'reports'] };
    const view = render(<InfoPanel stop={improving} tech={false} />);
    expect(view.container.querySelector('.panel__improving')?.textContent).toBe('Still improving: bank imports, reports');
  });

  it('offers the replay button only once the destination is reached', () => {
    const destination = stops.find((stop) => stop.kind === 'destination')!;
    const dest = destination.destination!;
    const open = render(<InfoPanel stop={{ ...destination, destination: { ...dest, reached: false } }} tech={false} />);
    expect(open.queryByRole('button', { name: 'Replay the celebration' })).toBeNull();
    open.unmount();
    const reached = render(<InfoPanel stop={{ ...destination, destination: { ...dest, reached: true } }} tech={false} />);
    expect(reached.getByRole('button', { name: 'Replay the celebration' })).toBeTruthy();
  });

  it('keeps the ticket plates for Tech view, collapsed under a Tickets (n) summary', () => {
    const next = stops.find((stop) => stop.kind === 'next' && (stop.plates?.length ?? 0) > 0)!;
    const { container } = render(<InfoPanel stop={next} tech={true} />);
    const details = container.querySelector('details.panel__tickets');
    expect(details).not.toBeNull();
    expect(details?.querySelector('summary')?.textContent).toBe(`Tickets (${next.total ?? next.plates?.length})`);
    // The plan words live here in Tech view, never in the Product panel above.
    expect(details?.textContent).toMatch(/\b(TD|BG|FT)-\d+\b/);
  });
});
