/**
 * The Y-axis billboard math, kept pure so the gate test runs it without a GL context.
 * The Signpost component is a thin shell around these three functions.
 */

/** The signed shortest delta from one yaw to another, in radians. */
export const shortAngle = (from: number, to: number) => {
  let delta = (to - from) % (Math.PI * 2);
  if (delta > Math.PI) delta -= Math.PI * 2;
  if (delta < -Math.PI) delta += Math.PI * 2;
  return delta;
};

/** The yaw that turns a board standing at (x, z) to face a camera at (eyeX, eyeZ). */
export const facingYaw = (x: number, z: number, eyeX: number, eyeZ: number) =>
  Math.atan2(eyeX - x, eyeZ - z);

/** One frame of the light lerp toward the goal yaw; fast enough to keep up, soft enough to never snap. */
export const turnToward = (current: number, goal: number, dt: number) => {
  const step = Math.min(dt, 0.1);
  return current + shortAngle(current, goal) * (1 - Math.exp(-6 * step));
};
