import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { bindWalk } from '../src/state/controls';
import { walk } from '../src/state/walk';

// Ten stops spread along the road, so a step is easy to see.
const STOPS = Array.from({ length: 10 }, (_, i) => i / 9);

describe('walking with the keys and the buttons', () => {
  let stage: HTMLDivElement;
  let unbind: () => void;

  beforeEach(() => {
    walk.setStops(STOPS);
    walk.jumpTo(0);
    for (let frame = 0; frame < 600 && !walk.settled; frame += 1) walk.tick(1 / 60);
    stage = document.createElement('div');
    stage.tabIndex = 0;
    document.body.appendChild(stage);
    unbind = bindWalk(stage);
  });

  afterEach(() => {
    unbind();
    stage.remove();
  });

  const key = (target: EventTarget, name: string) => {
    const event = new KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true });
    target.dispatchEvent(event);
    return event;
  };

  it('ignores PageDown on the window and on the page, and does not cancel it', () => {
    const event = key(window, 'PageDown');
    expect(walk.target).toBe(STOPS[0]);
    expect(event.defaultPrevented).toBe(false);
    const nav = document.createElement('nav');
    document.body.appendChild(nav);
    const fromNav = key(nav, 'PageDown');
    expect(walk.target).toBe(STOPS[0]);
    expect(fromNav.defaultPrevented).toBe(false);
    nav.remove();
  });

  it('moves on PageDown when the stage itself has focus', () => {
    const event = key(stage, 'PageDown');
    expect(walk.target).toBe(STOPS[1]);
    expect(event.defaultPrevented).toBe(true);
  });

  it('maps the arrows, Home and End on the stage', () => {
    key(stage, 'ArrowDown');
    expect(walk.target).toBe(STOPS[1]);
    key(stage, 'ArrowRight');
    expect(walk.target).toBe(STOPS[2]);
    key(stage, 'ArrowUp');
    expect(walk.target).toBe(STOPS[1]);
    key(stage, 'ArrowLeft');
    expect(walk.target).toBe(STOPS[0]);
    key(stage, 'End');
    expect(walk.target).toBe(STOPS[9]);
    key(stage, 'Home');
    expect(walk.target).toBe(STOPS[0]);
  });

  it('does not move on the wheel, and does not cancel it', () => {
    const wheel = new WheelEvent('wheel', { deltaY: 120, bubbles: true, cancelable: true });
    stage.dispatchEvent(wheel);
    expect(walk.target).toBe(STOPS[0]);
    expect(wheel.defaultPrevented).toBe(false);
  });

  it('does not move on a pointer move across the stage', () => {
    stage.dispatchEvent(new MouseEvent('pointermove', { clientY: 100, bubbles: true }));
    stage.dispatchEvent(new MouseEvent('pointermove', { clientY: 300, bubbles: true }));
    expect(walk.target).toBe(STOPS[0]);
  });

  it('steps from the current target, so two quick presses move two stops', () => {
    walk.stepBy(1);
    walk.stepBy(1);
    expect(walk.target).toBe(STOPS[2]);
    walk.stepBy(-1);
    expect(walk.target).toBe(STOPS[1]);
  });

  it('stops at the ends rather than wrapping', () => {
    walk.stepBy(-1);
    expect(walk.target).toBe(STOPS[0]);
    walk.jumpTo(9);
    walk.stepBy(1);
    expect(walk.target).toBe(STOPS[9]);
  });
});
