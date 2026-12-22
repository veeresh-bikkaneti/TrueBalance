import * as THREE from 'three';
import { at, boardAt } from './curve';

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

// While reading a stop: close enough that the board fills the frame, still behind the walker.
const STOP_BACK = 4.8;
const STOP_SIDE = 0.7;
const STOP_ABOVE_DECK = 2.4;

// At the final destination the camera pulls all the way back: the reveal of the whole road.
const DEST_BACK = MAX_DISTANCE;
const DEST_ABOVE_DECK = MAX_ABOVE_DECK;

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

/** The camera goal and look target for one frame of the walk. Pure, so tests can check every stop. */
export function cameraPose(progress: number, index: number, count: number, read: number): Pose {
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

  // Reading: still behind the walker on the road, swung a little toward the board, high enough that
  // the deck stays under the frame. The look point sits between walker and board so both stay in view.
  // The last stop is the destination: the camera pulls to its full distance so the road reveals.
  const last = index === count - 1;
  const readPosition = here.pos
    .clone()
    .addScaledVector(here.tangent, -(last ? DEST_BACK : STOP_BACK))
    .addScaledVector(here.side, last ? 0 : board.sign * STOP_SIDE);
  readPosition.y = here.pos.y + (last ? DEST_ABOVE_DECK : STOP_ABOVE_DECK);
  clampToRoad(readPosition, here.pos);
  const head = here.pos.clone().setY(here.pos.y + 1.2);
  const face = board.place.clone().setY(board.place.y + 1.45);
  const readTarget = head.lerp(face, 0.45);

  return {
    position: walkPosition.lerp(readPosition, read),
    target: walkTarget.lerp(readTarget, read),
  };
}
