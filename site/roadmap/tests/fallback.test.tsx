import { readFileSync } from 'node:fs';
import { fireEvent, render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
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

describe('the list is a working way to read the road (S20)', () => {
  it('gives every stop an id, so the strip can scroll to it and focus it', () => {
    const { container } = render(<RoadFallback stops={stops} tech={false} />);
    for (const stop of stops) {
      const item = container.querySelector(`[id="stop-${stop.id}"]`);
      expect(item?.getAttribute('data-stop'), `stop ${stop.id}`).toBe(stop.id);
      expect(item?.getAttribute('tabindex')).toBe('-1');
    }
  });

  it('shows "Back to the 3D road" only when WebGL exists, and calls back when pressed', () => {
    const { unmount } = render(<RoadFallback stops={stops} tech={false} />);
    expect(screen.queryByRole('button', { name: 'Back to the 3D road' })).toBeNull();
    unmount();
    const back = vi.fn();
    render(<RoadFallback stops={stops} tech={false} onBack={back} />);
    fireEvent.click(screen.getByRole('button', { name: 'Back to the 3D road' }));
    expect(back).toHaveBeenCalledTimes(1);
  });

  it('draws no thumbnail on a card, and shows "Still improving" where a feature has it', () => {
    const feature = { ...stops.find((stop) => stop.kind === 'today')!, improving: ['bank imports'] };
    const { container } = render(<RoadFallback stops={[feature]} tech={false} />);
    expect(container.querySelector('.thumb')).toBeNull();
    expect(container.querySelector('.panel__improving')?.textContent).toBe('Still improving: bank imports');
  });
});
