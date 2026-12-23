import { readFileSync } from 'node:fs';
import * as THREE from 'three';
import { describe, expect, it } from 'vitest';
import mission from '../src/content/mission.json';
import { parseBoard, parseReleases } from '../src/data/parseBacklog';
import { buildStops, type Mission } from '../src/data/stops';
import { FOV, cameraPose } from '../src/scene/camera';
import { at, stopPositions } from '../src/scene/curve';
import { boardKindOf } from '../src/scene/sizes';

const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
const board = parseBoard(read('../../../docs/backlog/backlog.md'));
const stops = buildStops(board, mission as Mission, parseReleases(read('../../../CHANGELOG.md')));
const ts = stopPositions(stops.length);

// Narrower than the page's own canvas, so anything that fits here fits on the wide page too.
const ASPECT = 1.5;
// The walker stands about 1.6 units tall: check feet, coat and cap.
const WALKER_HEIGHTS = [0.1, 0.9, 1.7];

function frameAt(index: number, read = 1) {
  const { position, target } = cameraPose(ts[index], index, stops.length, read, ASPECT, boardKindOf(stops[index].kind));
  const camera = new THREE.PerspectiveCamera(FOV, ASPECT, 0.1, 220);
  camera.position.copy(position);
  camera.lookAt(target);
  camera.updateMatrixWorld();
  return camera;
}

/** Screen position in normalized device coordinates: inside the frame means |x|, |y| < 1. */
function project(camera: THREE.PerspectiveCamera, worldPoint: THREE.Vector3): THREE.Vector3 {
  return worldPoint.clone().project(camera);
}

describe('the camera at every stop', () => {
  it('stays above the road deck while walking and while reading', () => {
    for (let i = 0; i < stops.length; i += 1) {
      const deck = at(ts[i]).pos.y;
      for (const reading of [0, 0.5, 1]) {
        const { position } = cameraPose(ts[i], i, stops.length, reading, ASPECT, boardKindOf(stops[i].kind));
        expect(position.y).toBeGreaterThan(deck + 1.5);
      }
    }
  });

  // While walking the walker stays in frame. While reading, the camera fills the frame with the board
  // (framing.test.ts), and the walker stands on the road a board's width away, so it can leave the
  // frame; the walk test below checks the walking pose only.
  it('keeps the walker inside the frame at every stop while walking', () => {
    for (let i = 0; i < stops.length; i += 1) {
      const camera = frameAt(i, 0);
      const here = at(ts[i]);
      for (const height of WALKER_HEIGHTS) {
        const seen = project(camera, here.pos.clone().setY(here.pos.y + height));
        expect(Math.abs(seen.x), `stop ${stops[i].id}, height ${height}, x`).toBeLessThan(0.92);
        expect(Math.abs(seen.y), `stop ${stops[i].id}, height ${height}, y`).toBeLessThan(0.92);
      }
    }
  });

  it('stands behind the walker at a clamped height and distance while walking', () => {
    for (let i = 0; i < stops.length; i += 1) {
      const { position } = cameraPose(ts[i], i, stops.length, 0, ASPECT, boardKindOf(stops[i].kind));
      const here = at(ts[i]);
      const flat = position.clone().sub(here.pos).setY(0);
      expect(
        flat.dot(here.tangent.clone().setY(0).normalize()),
        `stop ${stops[i].id} is ahead of the walker`,
      ).toBeLessThan(-2);
      expect(flat.length()).toBeGreaterThanOrEqual(3.5);
      expect(flat.length()).toBeLessThanOrEqual(8.2 + 1e-9);
      expect(position.y).toBeGreaterThanOrEqual(here.pos.y + 2);
      expect(position.y).toBeLessThanOrEqual(here.pos.y + 4.4);
    }
  });

  // Reading is framed by the board's size and the aspect (framing.test.ts), not by the walking clamp:
  // a banner at a phone aspect needs about 9.7 units, past MAX_DISTANCE. So here only the height and
  // the side of the walker are checked.
  it('stays behind the walker and above the deck while reading', () => {
    for (let i = 0; i < stops.length; i += 1) {
      const { position } = cameraPose(ts[i], i, stops.length, 1, ASPECT, boardKindOf(stops[i].kind));
      const here = at(ts[i]);
      const flat = position.clone().sub(here.pos).setY(0);
      expect(flat.dot(here.tangent.clone().setY(0).normalize()), `stop ${stops[i].id}`).toBeLessThan(0);
      expect(position.y).toBeGreaterThanOrEqual(here.pos.y + 2);
    }
  });
});
