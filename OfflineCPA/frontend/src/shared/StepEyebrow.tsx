import type { Route } from './route';
import { stepPlace } from './steps';

/**
 * "Step 2 of 10", counted from the same route list the shell step pills show, so the two cannot disagree.
 * Nothing is shown for a screen whose place is unknown, or for a section with a single step.
 */
export function StepEyebrow({ routes, path }: { routes: readonly Route[]; path: string }) {
  const place = stepPlace(routes, path);
  if (!place || place.total < 2) return null;
  return (
    <p className="eyebrow">
      Step {place.position} of {place.total}
    </p>
  );
}
