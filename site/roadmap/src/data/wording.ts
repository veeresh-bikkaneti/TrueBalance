import { boardChart, overall } from './boardChart';
import type { Board, Release } from './parseBacklog';
import type { Mission } from './stops';

/**
 * The only place Product wording is derived. Pages and stops read their sentences from here, and
 * every number in a sentence comes from the board or the release data, never typed in.
 */

export const MONTHS = [
  'January', 'February', 'March', 'April', 'May', 'June',
  'July', 'August', 'September', 'October', 'November', 'December',
];

/** "2026-12-20" reads "December 20, 2026". Anything else is shown as the owner wrote it. */
export function prettyDate(iso: string): string {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(iso);
  if (!match) return iso;
  return `${MONTHS[Number(match[2]) - 1]} ${Number(match[3])}, ${match[1]}`;
}

/** A published release is dated; a built one says so, and never shows a date it does not have. */
export function releaseLine(release: Release): string {
  if (!release.published) return 'Built, not yet published';
  return release.date ? `Released ${prettyDate(release.date)}` : 'Released';
}

/** A patch version (z > 0) is a small update; every other version is a release. */
export function releaseKind(version: string): string {
  const patch = Number(version.split('.')[2]);
  return Number.isFinite(patch) && patch > 0 ? 'Small update' : 'Release';
}

/** The delivery percent for the planned rows, bridged to the all-rows percent. */
export function deliverySentence(board: Board): string {
  const { delivery } = boardChart(board);
  const all = overall(board);
  return `${delivery.percent}% of the work planned for now is done. Work parked for later is left out; with it, the figure is ${all.percent}%.`;
}

export type Upcoming = { wave: string; goal: string; detail: string; tickets: string[]; done: number; total: number };

/**
 * The waves still to do, in board order. Now and Every wave are not waves to walk, and a wave
 * whose tickets are all done has nothing left to say.
 */
export function upcoming(board: Board, mission: Pick<Mission, 'waveGoals' | 'waveDetails'>): Upcoming[] {
  const order: string[] = [];
  for (const chunk of board.chunks) {
    if (chunk.wave === 'Now' || chunk.wave === 'Every wave') continue;
    if (!order.includes(chunk.wave)) order.push(chunk.wave);
  }
  return order.flatMap((wave) => {
    const tickets = [...new Set(board.chunks.filter((chunk) => chunk.wave === wave).flatMap((chunk) => chunk.tickets))];
    const done = tickets.filter((id) => board.byId.get(id)?.done).length;
    if (tickets.length > 0 && done === tickets.length) return [];
    return [
      {
        wave,
        goal: mission.waveGoals[wave] ?? 'More work is planned here.',
        detail: mission.waveDetails[wave] ?? '',
        tickets,
        done,
        total: tickets.length,
      },
    ];
  });
}
