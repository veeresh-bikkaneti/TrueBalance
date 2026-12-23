import * as THREE from 'three';
import type { StopKind } from '../data/stops';
import { boardAt } from './curve';

/**
 * The sizes of what is drawn beside the road, in scene units. Signpost, FinishArch and the camera
 * all read them from here, so the camera always frames what is drawn.
 */

/** Which shape a stop draws: a normal board, a taller mission or vision board, or the finish banner. */
export type BoardKind = 'board' | 'tall' | 'banner';

export const boardKindOf = (kind: StopKind): BoardKind =>
  kind === 'destination' ? 'banner' : kind === 'mission' || kind === 'vision' ? 'tall' : 'board';

/** The paper board's texture is 320 by 260 pixels. */
const BOARD_RATIO = 260 / 320;
/** Bottom of a board above the road deck. */
const BOARD_LIFT = 0.42;
export const BANNER_POST_HEIGHT = 3.2;
export const BANNER_SPAN = 3.4;
const BANNER_WIDTH = BANNER_SPAN + 0.6;
const BANNER_HEIGHT = 0.9;
/** The banner hangs just above the top of the posts. */
const BANNER_CENTRE = BANNER_POST_HEIGHT + 0.35;

export function boardSize(kind: BoardKind): { width: number; height: number } {
  if (kind === 'banner') return { width: BANNER_WIDTH, height: BANNER_HEIGHT };
  const width = kind === 'tall' ? 2.6 : 2.2;
  return { width, height: width * BOARD_RATIO };
}

/** Height of the centre of a board above the road deck it stands on. */
export function boardCentreHeight(kind: BoardKind): number {
  return kind === 'banner' ? BANNER_CENTRE : BOARD_LIFT + boardSize(kind).height / 2;
}

/** The centre of the drawn board for stop `index`, in world space. */
export function boardCentre(index: number, count: number, kind: BoardKind): THREE.Vector3 {
  const { place } = boardAt(index, count);
  return place.clone().setY(place.y + boardCentreHeight(kind));
}
