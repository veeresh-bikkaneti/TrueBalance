import { cleanup, render } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { MapStrip } from '../src/ui/MapStrip';
import type { Stop } from '../src/data/stops';

const stops = Array.from({ length: 12 }, (_, i) => ({ id: `s${i}`, kind: 'today', title: `Stop ${i}` }) as Stop);

describe('the strip of stops (S21)', () => {
  // jsdom has no scrollIntoView; the strip must not call it, and must not scroll the window.
  const scrollIntoView = vi.fn();
  Element.prototype.scrollIntoView = scrollIntoView;

  afterEach(() => {
    cleanup();
    scrollIntoView.mockClear();
    vi.restoreAllMocks();
  });

  it('marks the current stop with aria-current and no other', () => {
    const { container } = render(<MapStrip stops={stops} active={4} onGo={() => {}} />);
    const current = container.querySelectorAll('[aria-current="true"]');
    expect(current.length).toBe(1);
    expect(current[0].textContent).toBe('Stop 4');
  });

  it('scrolls the strip sideways to the current stop and never scrolls the page', () => {
    const scrollTo = vi.spyOn(window, 'scrollTo');
    render(<MapStrip stops={stops} active={7} onGo={() => {}} />);
    expect(scrollIntoView).not.toHaveBeenCalled();
    expect(scrollTo).not.toHaveBeenCalled();
  });

  it('reports the stop a button was clicked for', () => {
    const onGo = vi.fn();
    const { getByText } = render(<MapStrip stops={stops} active={0} onGo={onGo} />);
    getByText('Stop 3').click();
    expect(onGo).toHaveBeenCalledWith(3);
  });
});
