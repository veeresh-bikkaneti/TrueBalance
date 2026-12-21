import { readFileSync } from 'node:fs';
import { render } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import mission from '../src/content/mission.json';
import { parseBoard, parseReleases } from '../src/data/parseBacklog';
import { buildStops, type Mission } from '../src/data/stops';
import { RoadFallback } from '../src/ui/RoadFallback';

const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
const board = parseBoard(read('../../../docs/backlog/backlog.md'));
const stops = buildStops(board, mission as Mission, parseReleases(read('../../../CHANGELOG.md')));

describe('the plain version', () => {
  it('renders every stop of the road, in order', () => {
    const { container } = render(<RoadFallback stops={stops} percent={42} />);
    const drawn = [...container.querySelectorAll('[data-stop]')].map((node) => node.getAttribute('data-stop'));
    expect(drawn).toEqual(stops.map((stop) => stop.id));
    expect(container.textContent).toContain(mission.mission.title);
    expect(container.textContent).toContain(mission.vision.title);
  });

  it('renders the same ticket ids and states the 3D boards show', () => {
    const { container } = render(<RoadFallback stops={stops} percent={42} />);
    const shown = [...container.querySelectorAll('.plate__id')].map((node) => node.textContent ?? '');
    const expected = stops.flatMap((stop) => stop.plates.map((plate) => plate.id));
    expect(shown).toEqual(expected);
    expect(container.querySelectorAll('.plate--done').length).toBe(
      stops.flatMap((stop) => stop.plates).filter((plate) => plate.done).length,
    );
  });
});
