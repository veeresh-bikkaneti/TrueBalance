import { walk } from './walk';

/**
 * Mouse, wheel, touch and keys all move the same one number: where the mascot is walking to.
 * Up and scroll-down walk forward, down and scroll-up walk back, and a stop key jumps a whole stop.
 */
export function bindWalk(host: HTMLElement) {
  let lastY: number | null = null;

  const onPointer = (event: PointerEvent) => {
    if (lastY !== null) {
      const dy = event.clientY - lastY;
      if (Math.abs(dy) > 0.5) walk.advance(-dy * 0.0011);
    }
    lastY = event.clientY;
  };

  const onLeave = () => {
    lastY = null;
  };

  const onWheel = (event: WheelEvent) => {
    event.preventDefault();
    walk.advance(event.deltaY * 0.0004);
  };

  const step = (delta: number) => walk.advance(delta);

  const onKey = (event: KeyboardEvent) => {
    const target = event.target as HTMLElement | null;
    if (target && /^(INPUT|TEXTAREA|SELECT)$/.test(target.tagName)) return;
    switch (event.key) {
      case 'ArrowUp':
      case 'PageUp':
        walk.jumpTo(walk.index - 1);
        break;
      case 'ArrowDown':
      case 'PageDown':
        walk.jumpTo(walk.index + 1);
        break;
      case 'Home':
        walk.jumpTo(0);
        break;
      case 'End':
        walk.jumpTo(9999);
        break;
      case 'ArrowLeft':
        step(-0.01);
        break;
      case 'ArrowRight':
        step(0.01);
        break;
      default:
        return;
    }
    event.preventDefault();
  };

  host.addEventListener('pointermove', onPointer);
  host.addEventListener('pointerleave', onLeave);
  host.addEventListener('wheel', onWheel, { passive: false });
  window.addEventListener('keydown', onKey);
  return () => {
    host.removeEventListener('pointermove', onPointer);
    host.removeEventListener('pointerleave', onLeave);
    host.removeEventListener('wheel', onWheel);
    window.removeEventListener('keydown', onKey);
  };
}
