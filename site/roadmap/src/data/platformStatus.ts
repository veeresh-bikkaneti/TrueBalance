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
