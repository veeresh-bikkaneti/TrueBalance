import * as THREE from 'three';

const UP = new THREE.Vector3(0, 1, 0);

// A winding road on pillars, walking away from the viewer into the haze.
const POINTS: [number, number, number][] = [
  [0, 1.15, 16],
  [2.7, 1.3, 9],
  [-2.2, 1.45, 2],
  [2.4, 1.6, -6],
  [-2.8, 1.75, -15],
  [1.6, 1.9, -24],
  [-1.4, 2.02, -33],
  [0.2, 2.1, -42],
];

export const ROAD_WIDTH = 2.4;
export const HALF = ROAD_WIDTH / 2;
export const FIRST = 0.04;
export const LAST = 0.96;

export const road = new THREE.CatmullRomCurve3(
  POINTS.map((point) => new THREE.Vector3(...point)),
  false,
  'catmullrom',
  0.5,
);
road.arcLengthDivisions = 800;

export function at(t: number) {
  const clamped = Math.min(1, Math.max(0, t));
  const pos = road.getPointAt(clamped);
  const tangent = road.getTangentAt(clamped).normalize();
  const side = new THREE.Vector3().crossVectors(tangent, UP).normalize();
  return { pos, tangent, side };
}

export function stopT(index: number, count: number): number {
  if (count <= 1) return FIRST;
  return FIRST + ((LAST - FIRST) * index) / (count - 1);
}

export const stopPositions = (count: number) => Array.from({ length: count }, (_, i) => stopT(i, count));

/** Boards alternate sides of the road and face back across it, so the walker reads them head on.
 *  R8 Phase C: the wider offset (HALF + 2.1) keeps neighbouring signs from overlapping in depth
 *  from the camera at any stop, without shrinking the sign text. */
export function boardAt(index: number, count: number) {
  const t = stopT(index, count);
  const { pos, tangent, side } = at(t);
  const sign = index % 2 === 0 ? 1 : -1;
  const place = pos.clone().addScaledVector(side, sign * (HALF + 2.1));
  const yaw = Math.atan2(-sign * side.x, -sign * side.z);
  return { t, pos, tangent, side, sign, place, yaw };
}

/** A flat strip that follows the road, used for the surface and for the done-so-far line. */
export function ribbon(from: number, to: number, halfWidth: number, lift: number, segments: number) {
  const positions = new Float32Array((segments + 1) * 2 * 3);
  const indices: number[] = [];
  for (let i = 0; i <= segments; i += 1) {
    const { pos, side } = at(from + ((to - from) * i) / segments);
    const left = pos.clone().addScaledVector(side, -halfWidth);
    const right = pos.clone().addScaledVector(side, halfWidth);
    positions.set([left.x, left.y + lift, left.z, right.x, right.y + lift, right.z], i * 6);
    if (i < segments) {
      const a = i * 2;
      indices.push(a, a + 1, a + 2, a + 1, a + 3, a + 2);
    }
  }
  const geometry = new THREE.BufferGeometry();
  geometry.setAttribute('position', new THREE.BufferAttribute(positions, 3));
  geometry.setIndex(indices);
  geometry.computeVertexNormals();
  return geometry;
}
