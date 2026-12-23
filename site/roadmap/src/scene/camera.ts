import * as THREE from 'three';
import { at, boardAt } from './curve';
import { type BoardKind, boardCentre, boardSize } from './sizes';

/** Keep in step with the Canvas camera in Scene.tsx. */
export const FOV = 42;

// The camera never dips into the road deck and never crowds or loses the walker.
const MIN_ABOVE_DECK = 2;
const MAX_ABOVE_DECK = 4.4;
const MIN_DISTANCE = 3.5;
const MAX_DISTANCE = 8.2;

// While walking: behind and above, looking down the road.
const FOLLOW_BACK = 8.2;
const FOLLOW_SIDE = 1.4;
const FOLLOW_LOOK_AHEAD = 6;

// While reading a stop: the board is framed whole, so the distance comes from the board's size and the
// aspect (see readDistance). The camera sits behind the walker, a little to the far side of the road, so the road runs beside the sign, and above.
const READ_LIFT = 0.36;
const READ_TOWARD_ROAD = -0.15;
/**
 * The board fills this share of the half-frame. It leaves room for the road beside the sign, and keeps
 * every corner well inside the 95% line the framing test checks.
 */
const FRAME_FILL = 0.74;

export type Pose = { position: THREE.Vector3; target: THREE.Vector3 };

/** Clamp a camera goal to sit above the road deck and a walkable distance from the walker. */
function clampToRoad(position: THREE.Vector3, walker: THREE.Vector3) {
  position.y = THREE.MathUtils.clamp(position.y, walker.y + MIN_ABOVE_DECK, walker.y + MAX_ABOVE_DECK);
  const flat = new THREE.Vector3(position.x - walker.x, 0, position.z - walker.z);
  const distance = THREE.MathUtils.clamp(flat.length(), MIN_DISTANCE, MAX_DISTANCE);
  if (flat.lengthSq() > 1e-6) {
    flat.normalize().multiplyScalar(distance);
    position.x = walker.x + flat.x;
    position.z = walker.z + flat.z;
  }
}

/**
 * How far back the camera must sit so a board fits the frame at this aspect (width / height).
 * Closed form. The view is pitched by `sine` (the magnitude of the view's vertical component), so the
 * board's top and bottom corners sit `halfHeight * sine` nearer the camera than its centre. Pushing the
 * distance out by that much keeps the corners inside FRAME_FILL of the half-frame, both ways.
 */
export function readDistance(halfWidth: number, halfHeight: number, aspect: number, sine: number): number {
  const tanV = Math.tan(THREE.MathUtils.degToRad(FOV / 2));
  const tanH = tanV * aspect;
  const cosine = Math.sqrt(Math.max(0, 1 - sine * sine));
  const fitWide = halfWidth / (FRAME_FILL * tanH);
  const fitTall = (halfHeight * cosine) / (FRAME_FILL * tanV);
  return halfHeight * sine + Math.max(fitWide, fitTall);
}

/** The camera goal and look target for one frame of the walk. Pure, so tests can check every stop. */
export function cameraPose(
  progress: number,
  index: number,
  count: number,
  read: number,
  aspect: number,
  kind: BoardKind,
): Pose {
  const here = at(progress);
  const board = boardAt(index, count);

  // Walking: behind and above the walker, looking down the road.
  const walkPosition = here.pos
    .clone()
    .addScaledVector(here.tangent, -FOLLOW_BACK)
    .addScaledVector(here.side, FOLLOW_SIDE);
  walkPosition.y = here.pos.y + MAX_ABOVE_DECK;
  clampToRoad(walkPosition, here.pos);
  const walkTarget = here.pos.clone().addScaledVector(here.tangent, FOLLOW_LOOK_AHEAD).setY(here.pos.y + 0.8);

  // Reading: aim at the board's centre and pull back along a line behind it, toward the road.
  const centre = boardCentre(index, count, kind);
  const { width, height } = boardSize(kind);
  const away = here.tangent
    .clone()
    .multiplyScalar(-1)
    .addScaledVector(here.side, -board.sign * READ_TOWARD_ROAD)
    .setY(READ_LIFT)
    .normalize();
  const distance = readDistance(width / 2, height / 2, aspect, Math.abs(away.y));
  const readPosition = centre.clone().addScaledVector(away, distance);
  readPosition.y = Math.max(readPosition.y, here.pos.y + MIN_ABOVE_DECK);
  const readTarget = centre;

  return {
    position: walkPosition.lerp(readPosition, read),
    target: walkTarget.lerp(readTarget, read),
  };
}
