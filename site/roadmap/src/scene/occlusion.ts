import * as THREE from 'three';
import { facingPitch, facingYaw } from './billboard';
import { type BoardKind, boardSize } from './sizes';

export type Rect = { left: number; right: number; top: number; bottom: number };

/** The four corners of a board as drawn, turned and tilted to face `eye`: bottom left, bottom right, top right, top left. */
export function boardCorners(centre: THREE.Vector3, kind: BoardKind, eye: THREE.Vector3): THREE.Vector3[] {
  const { width, height } = boardSize(kind);
  const yaw = facingYaw(centre.x, centre.z, eye.x, eye.z);
  const pitch = facingPitch(eye.y - centre.y, Math.hypot(eye.x - centre.x, eye.z - centre.z));
  const turn = new THREE.Euler(pitch, yaw, 0, 'YXZ');
  return [
    [-1, -1],
    [1, -1],
    [1, 1],
    [-1, 1],
  ].map(([sx, sy]) => new THREE.Vector3((sx * width) / 2, (sy * height) / 2, 0).applyEuler(turn).add(centre));
}

/** The screen rectangle (normalized device coordinates) that a set of world points covers. */
export function projectRect(camera: THREE.Camera, points: THREE.Vector3[]): Rect {
  const rect = { left: Infinity, right: -Infinity, top: -Infinity, bottom: Infinity };
  for (const point of points) {
    const seen = point.clone().project(camera);
    rect.left = Math.min(rect.left, seen.x);
    rect.right = Math.max(rect.right, seen.x);
    rect.bottom = Math.min(rect.bottom, seen.y);
    rect.top = Math.max(rect.top, seen.y);
  }
  return rect;
}

const overlaps = (a: Rect, b: Rect) => a.left < b.right && b.left < a.right && a.bottom < b.top && b.bottom < a.top;

/**
 * While reading stop `current`, which other signs to hide: any whose screen rectangle overlaps the
 * current sign's, or that stands between the camera and the current sign. Pure, so it is tested
 * without a GL context. `depths` is each sign's distance from the camera.
 */
export function hiddenWhileReading(current: number, rects: Rect[], depths: number[]): Set<number> {
  const hidden = new Set<number>();
  rects.forEach((rect, i) => {
    if (i === current) return;
    if (overlaps(rect, rects[current]) || depths[i] < depths[current]) hidden.add(i);
  });
  return hidden;
}
