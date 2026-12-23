import { readFileSync } from 'node:fs';
import * as THREE from 'three';
import { describe, expect, it } from 'vitest';
import mission from '../src/content/mission.json';
import { parseBoard, parseReleases } from '../src/data/parseBacklog';
import { buildStops, type Mission } from '../src/data/stops';
import { FOV, cameraPose } from '../src/scene/camera';
import { boardKindOf, boardCentre, type BoardKind } from '../src/scene/sizes';
import { at, stopPositions } from '../src/scene/curve';
import { boardCorners, hiddenWhileReading, projectRect } from '../src/scene/occlusion';

const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
const board = parseBoard(read('../../../docs/backlog/backlog.md'));
const stops = buildStops(board, mission as Mission, parseReleases(read('../../../CHANGELOG.md')));
const ts = stopPositions(stops.length);
const ASPECTS = [0.6, 0.75, 1, 1.6];

const corners = (index: number, kind: BoardKind, eye: THREE.Vector3) =>
  boardCorners(boardCentre(index, stops.length, kind), kind, eye);

function cameraAt(index: number, aspect: number, read = 1) {
  const kind = boardKindOf(stops[index].kind);
  const pose = cameraPose(ts[index], index, stops.length, read, aspect, kind);
  const camera = new THREE.PerspectiveCamera(FOV, aspect, 0.1, 220);
  camera.position.copy(pose.position);
  camera.lookAt(pose.target);
  camera.updateMatrixWorld();
  return { camera, pose, kind };
}

describe('the sign fills the frame at every stop and aspect', () => {
  it('keeps all four corners of the current sign inside 95% of the frame', () => {
    for (const aspect of ASPECTS) {
      for (let i = 0; i < stops.length; i += 1) {
        const { camera, pose, kind } = cameraAt(i, aspect);
        for (const corner of corners(i, kind, pose.position)) {
          const seen = corner.clone().project(camera);
          const where = `stop ${stops[i].id}, aspect ${aspect}`;
          expect(Math.abs(seen.x), `${where}, x`).toBeLessThanOrEqual(0.95);
          expect(Math.abs(seen.y), `${where}, y`).toBeLessThanOrEqual(0.95);
        }
      }
    }
  });

  it('pulls the destination banner back far enough at a narrow phone aspect', () => {
    const last = stops.length - 1;
    const { pose } = cameraAt(last, 0.6);
    expect(pose.position.distanceTo(boardCentre(last, stops.length, 'banner'))).toBeGreaterThan(9);
  });

  it('reframes when the aspect changes (a resize)', () => {
    const narrow = cameraAt(2, 0.6).pose.position;
    const wide = cameraAt(2, 1.6).pose.position;
    expect(narrow.distanceTo(wide)).toBeGreaterThan(0.5);
  });

  it('keeps the camera above the road deck while reading', () => {
    for (let i = 0; i < stops.length; i += 1) {
      const { pose } = cameraAt(i, 0.75);
      expect(pose.position.y).toBeGreaterThan(at(ts[i]).pos.y + 1.5);
    }
  });
});

describe('the sign reads square to the camera', () => {
  it('shows its top edge as wide as its bottom edge', () => {
    for (let i = 0; i < stops.length; i += 1) {
      const { camera, pose, kind } = cameraAt(i, 1.2);
      const [bl, br, tr, tl] = corners(i, kind, pose.position).map((corner) => corner.project(camera));
      expect((tr.x - tl.x) / (br.x - bl.x), `stop ${stops[i].id}`).toBeCloseTo(1, 1);
    }
  });
});

describe('the walker does not cover the sign being read', () => {
  it('keeps a rough walker box clear of the sign rectangle', () => {
    for (const aspect of [0.75, 1.5]) {
      for (let i = 0; i < stops.length; i += 1) {
        const { camera, pose, kind } = cameraAt(i, aspect);
        const here = at(ts[i]);
        const walker: THREE.Vector3[] = [];
        for (const along of [-0.3, 0.3]) {
          for (const across of [-0.3, 0.3]) {
            for (const height of [0.1, 1.7]) {
              walker.push(
                here.pos
                  .clone()
                  .addScaledVector(here.tangent, along)
                  .addScaledVector(here.side, across)
                  .setY(here.pos.y + height),
              );
            }
          }
        }
        const sign = projectRect(camera, corners(i, kind, pose.position));
        const body = projectRect(camera, walker);
        const overlaps = sign.left < body.right && body.left < sign.right && sign.top < body.bottom && body.top < sign.bottom;
        expect(overlaps, `stop ${stops[i].id}, aspect ${aspect}`).toBe(false);
      }
    }
  });
});

describe('signs that sit in the way are hidden while reading', () => {
  // rect(left, right, top, bottom): top is the larger y.
  const rect = (left: number, right: number, top: number, bottom: number) => ({ left, right, top, bottom });

  it('hides a sign whose rectangle overlaps the current one', () => {
    const current = rect(-0.5, 0.5, 0.5, -0.5);
    const rects = [current, rect(0.3, 0.9, 0.2, -0.2), rect(0.6, 0.9, 0.9, 0.6)];
    const depths = [5, 6, 6];
    expect([...hiddenWhileReading(0, rects, depths)]).toEqual([1]);
  });

  it('hides a sign that stands between the camera and the current sign', () => {
    const current = rect(-0.5, 0.5, 0.5, -0.5);
    const rects = [current, rect(0.8, 0.95, 0.95, 0.8)];
    const depths = [6, 2];
    expect([...hiddenWhileReading(0, rects, depths)]).toEqual([1]);
  });

  it('hides nothing when no other sign is in the way', () => {
    const rects = [rect(-0.5, 0.5, 0.5, -0.5), rect(0.8, 0.95, 0.95, 0.8)];
    expect(hiddenWhileReading(0, rects, [5, 9]).size).toBe(0);
  });
});
