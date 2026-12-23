import { walk } from './walk';

/**
 * The keys walk the road one stop at a time, and only when the stage itself has focus. The page keeps
 * its own keys (Page Down scrolls the page, the wheel scrolls it) and the pointer does not walk the
 * mascot: the walker moves only when a stop is asked for.
 */
export function bindWalk(stage: HTMLElement) {
  const onKey = (event: KeyboardEvent) => {
    if (event.target !== stage) return;
    switch (event.key) {
      case 'ArrowUp':
      case 'ArrowLeft':
      case 'PageUp':
        walk.stepBy(-1);
        break;
      case 'ArrowDown':
      case 'ArrowRight':
      case 'PageDown':
        walk.stepBy(1);
        break;
      case 'Home':
        walk.jumpTo(0);
        break;
      case 'End':
        walk.jumpTo(Number.MAX_SAFE_INTEGER);
        break;
      default:
        return;
    }
    event.preventDefault();
  };

  stage.addEventListener('keydown', onKey);
  return () => stage.removeEventListener('keydown', onKey);
}
