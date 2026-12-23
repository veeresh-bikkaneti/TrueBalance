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
  /** Every FT row is done and no open BG row is at Must. */
  works: boolean;
  status: 'Works today' | 'Coming';
  /** Plain sentences for the open rows, deduped. */
  improving: string[];
};

const FALLBACK_IMPROVING = 'Small fixes are still being made.';

export function rollUp(features: Feature[], board: Board, stillImproving: Record<string, string> = {}): FeatureRoll[] {
  return features.map((feature) => {
    const ids = feature.rows ?? [];
    const done = ids.filter((id) => board.byId.get(id)?.done).length;
    const everyFeatureRowDone = ids.filter((id) => id.startsWith('FT-')).every((id) => Boolean(board.byId.get(id)?.done));
    const mustOpen = ids.some((id) => {
      const row = board.byId.get(id);
      return id.startsWith('BG-') && row !== undefined && !row.done && row.severity === 'Must';
    });
    const works = ids.length > 0 && everyFeatureRowDone && !mustOpen;

    const improving: string[] = [];
    for (const id of ids) {
      if (board.byId.get(id)?.done) continue;
      const line = stillImproving[id] ?? FALLBACK_IMPROVING;
      if (!improving.includes(line)) improving.push(line);
    }

    return {
      ...feature,
      ids,
      done,
      total: ids.length,
      works,
      status: works ? 'Works today' : 'Coming',
      improving,
    };
  });
}
