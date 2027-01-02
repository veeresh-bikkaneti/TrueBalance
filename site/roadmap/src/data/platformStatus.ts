import type { Stage, Staging } from './boardStages';
import type { Board, Platform, Row } from './parseBacklog';
import plainNamesJson from '../content/plain-names.json';

/**
 * Per-platform counts for the Board's status section, read from the same rows the rest of the
 * board reads. A row counts when it is not tagged Plan: Later; it is done when its box is checked
 * or its status is Done (parseBacklog sets `done`). Android rows are the ones whose gap starts "Android:".
 */

export type PlatformStatus = { platform: Platform; done: number; total: number; percent: number; open: Row[] };

export const PLATFORMS: Platform[] = ['Windows', 'Android'];

/** Rows of one platform that are in the launch scope: everything not held back as Later. */
export function platformRows(board: Board, platform: Platform): Row[] {
  return board.rows.filter((row) => !row.later && row.platform === platform);
}

export function platformStatus(board: Board): PlatformStatus[] {
  return PLATFORMS.map((platform) => {
    const rows = platformRows(board, platform);
    const open = rows.filter((row) => !row.done);
    const done = rows.length - open.length;
    return { platform, done, total: rows.length, percent: rows.length ? Math.round((done / rows.length) * 100) : 0, open };
  });
}

const PLAIN_NAMES = plainNamesJson as Record<string, string>;

/** The plain feature name: from plain-names.json when listed, else the gap's first clause. */
export function plainName(row: Pick<Row, 'id' | 'gap'>): string {
  return PLAIN_NAMES[row.id] ?? row.gap.replace(/^Android:\s*/, '').split(/[:;,.]/)[0].trim();
}

/** The line under the Windows donut, in the theme accent color. */
export const FUTURE_NOTE = 'Future releases will support Android too.';
/** Shown under the Windows donut when the pull list did not load; the ring then draws done only. */
export const NOT_LOADED = 'Live stages not loaded, showing done only';

/** The Windows ring's stages, in the order they run clockwise from the top. */
export const RING_STAGES = ['Delivered', 'PR', 'QA', 'In progress', 'New'] as const;
export type RingStage = (typeof RING_STAGES)[number];
/** The words each stage is called on the page. PR reads as Peer review. */
export const RING_WORDS: Record<RingStage, string> = {
  Delivered: 'Delivered',
  PR: 'Peer review',
  QA: 'QA',
  'In progress': 'In progress',
  New: 'New',
};

export type RingSlice = { stage: RingStage; count: number };

/**
 * The Windows donut's numbers. `slices` run in ring order and add up to `total` when the pull list
 * is live. When it is not, only Delivered is listed and `message` says so.
 */
export type WindowsRing = {
  total: number;
  done: number;
  percent: number;
  live: boolean;
  message: string | null;
  slices: RingSlice[];
  note: string;
};

/** The Windows donut, from the Windows launch rows and the staged board. Android rows are never in it. */
export function windowsRing(board: Board, staging: Staging): WindowsRing {
  const card = platformStatus(board).find((status) => status.platform === 'Windows');
  const done = card?.done ?? 0;
  const total = card?.total ?? 0;
  const percent = card?.percent ?? 0;
  if (!staging.live) {
    return { total, done, percent, live: false, message: NOT_LOADED, slices: [{ stage: 'Delivered', count: done }], note: FUTURE_NOTE };
  }
  const stageOf = new Map<string, Stage>(staging.items.map((item) => [item.row.id, item.stage]));
  const count: Record<RingStage, number> = { Delivered: done, PR: 0, QA: 0, 'In progress': 0, New: 0 };
  // An open row that a merged pull already names is still open here, so it counts as New until ticked.
  for (const row of card?.open ?? []) {
    const stage = stageOf.get(row.id);
    if (stage === 'PR' || stage === 'QA' || stage === 'In progress') count[stage] += 1;
    else count.New += 1;
  }
  return {
    total,
    done,
    percent,
    live: true,
    message: null,
    slices: RING_STAGES.map((stage) => ({ stage, count: count[stage] })),
    note: FUTURE_NOTE,
  };
}
