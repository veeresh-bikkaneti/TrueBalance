import { readFileSync } from 'node:fs';
import { render } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import mission from '../src/content/mission.json';
import { parseBoard, parseReleases } from '../src/data/parseBacklog';
import { buildStops, type Mission } from '../src/data/stops';
import { RoadFallback } from '../src/ui/RoadFallback';

const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
const board = parseBoard(read('../../../docs/backlog/backlog.md'));
const stops = buildStops(board, mission as Mission, parseReleases(read('../../../CHANGELOG.md')), new Date('2026-12-22T00:00:00Z'));

describe('the plain version', () => {
  it('renders every stop of the road, in order', () => {
    const { container } = render(<RoadFallback stops={stops} tech={false} />);
    const drawn = [...container.querySelectorAll('[data-stop]')].map((node) => node.getAttribute('data-stop'));
    expect(drawn).toEqual(stops.map((stop) => stop.id));
    expect(container.textContent).toContain(mission.mission.title);
    expect(container.textContent).toContain(mission.vision.title);
  });

  it('keeps the product view clean: no ticket ids, no counts, no plates', () => {
    const { container } = render(<RoadFallback stops={stops} tech={false} />);
    expect(container.querySelectorAll('.plate__id').length).toBe(0);
    expect(container.textContent).not.toMatch(/\b(?:FT|BG|TD)-\d+\b/);
    expect(container.textContent).not.toMatch(/\b\d+ \/ \d+\b/);
  });

  it('shows the destination with its date line and forecast, calm and still', () => {
    const { container } = render(<RoadFallback stops={stops} tech={false} />);
    expect(container.textContent).toContain('Date to be set');
    expect(container.textContent).toContain('Forecast from current pace');
  });

  it('adds the plates and counts back in tech view', () => {
    const { container } = render(<RoadFallback stops={stops} tech={true} />);
    const shown = [...container.querySelectorAll('.plate__id')].map((node) => node.textContent ?? '');
    expect(shown.length).toBeGreaterThan(0);
    expect(shown.every((id) => /^(?:FT|BG|TD)-\d+$/.test(id))).toBe(true);
  });
});
