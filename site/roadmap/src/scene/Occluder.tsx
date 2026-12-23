import { useFrame, useThree } from '@react-three/fiber';
import { walk } from '../state/walk';
import { boardCorners, hiddenWhileReading, projectRect, type Rect } from './occlusion';
import { type BoardKind, boardCentre } from './sizes';

/**
 * While the walker reads a stop, works out which other signs to hide and hands the set to the walk
 * state. While walking the set is empty, so every sign comes back.
 */
export function Occluder({ kinds, count }: { kinds: BoardKind[]; count: number }) {
  const { camera } = useThree();

  useFrame(() => {
    if (!walk.reading || count === 0) {
      if (walk.hidden.size) walk.setHidden(new Set());
      return;
    }
    const rects: Rect[] = [];
    const depths: number[] = [];
    for (let i = 0; i < count; i += 1) {
      const centre = boardCentre(i, count, kinds[i]);
      rects.push(projectRect(camera, boardCorners(centre, kinds[i], camera.position)));
      depths.push(camera.position.distanceTo(centre));
    }
    walk.setHidden(hiddenWhileReading(walk.index, rects, depths));
  });

  return null;
}
