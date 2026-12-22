import type { Board } from './parseBacklog';
import type { Feature } from './stops';

/**
 * The feature map: which board rows roll up into which visitor-facing feature. The rows are
 * data for the Tech view links; the Product view renders the title, the benefit and the state,
 * never the IDs.
 */
export type FeatureRoll = Feature & {
  ids: string[];
  done: number;
  total: number;
  complete: boolean;
};

export function rollUp(features: Feature[], board: Board): FeatureRoll[] {
  return features.map((feature) => {
    const ids = feature.rows ?? [];
    const done = ids.filter((id) => board.byId.get(id)?.done).length;
    return { ...feature, ids, done, total: ids.length, complete: ids.length > 0 && done === ids.length };
  });
}

/** The wave goals with their live done state, for the "what's next" cards. */
export type NextRoll = { wave: string; goal: string; detail: string; done: number; total: number };

export function nextGoals(goals: Record<string, string>, board: Board): NextRoll[] {
  const waves: string[] = [];
  for (const chunk of board.chunks) {
    if (chunk.wave === 'Now' || chunk.wave === 'Every wave') continue;
    if (!waves.includes(chunk.wave)) waves.push(chunk.wave);
  }
  return waves.map((wave) => {
    const tickets = board.chunks.filter((chunk) => chunk.wave === wave).flatMap((chunk) => chunk.tickets);
    const done = tickets.filter((id) => board.byId.get(id)?.done).length;
    return {
      wave,
      goal: goals[wave] ?? wave,
      detail: '',
      done,
      total: tickets.length,
    };
  });
}
