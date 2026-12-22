import { describe, expect, it } from 'vitest';
import { facingYaw, shortAngle, turnToward } from '../src/scene/billboard';

const DEG = Math.PI / 180;

// Three camera poses along the walk: the start of the road, a middle stop, the destination.
// A board beside the road at one of the stops, and the fixed yaw the old code left it at.
const board = { x: 2.6, z: 0 };
const poses = [
  { name: 'start of the road', eye: { x: 3.4, z: 22 } },
  { name: 'a middle stop', eye: { x: -2.5, z: 4 } },
  { name: 'the destination', eye: { x: 1.2, z: -18 } },
];

describe('the sign boards turn to face the camera', () => {
  for (const pose of poses) {
    it(`reads within 5 degrees at the ${pose.name}`, () => {
      const goal = facingYaw(board.x, board.z, pose.eye.x, pose.eye.z);
      // Start from the old fixed yaw and let the per-frame lerp run two seconds at 60 fps,
      // exactly the loop Signpost's useFrame runs.
      let yaw = 1.1;
      for (let frame = 0; frame < 120; frame += 1) yaw = turnToward(yaw, goal, 1 / 60);
      expect(Math.abs(shortAngle(yaw, goal))).toBeLessThan(5 * DEG);
    });
  }

  it('never snaps: one frame covers only a fraction of the remaining angle', () => {
    const goal = facingYaw(0, 0, 10, 0);
    const next = turnToward(0, goal, 1 / 60);
    const moved = Math.abs(shortAngle(0, next));
    expect(moved).toBeGreaterThan(0);
    expect(moved).toBeLessThan(Math.abs(shortAngle(0, goal)));
  });

  it('takes the short way round, whichever side the camera is on', () => {
    const goal = facingYaw(0, 0, -10, 0.001);
    let yaw = 3.0;
    for (let frame = 0; frame < 120; frame += 1) yaw = turnToward(yaw, goal, 1 / 60);
    expect(Math.abs(shortAngle(yaw, goal))).toBeLessThan(5 * DEG);
  });
});
