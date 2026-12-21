import type { Board, Release } from './parseBacklog';

export type Block = { eyebrow: string; title: string; body: string };

/** The words on the road. One editable file: src/content/mission.json. */
export type Mission = {
  mission: Block;
  values: Block[];
  vision: Block;
  note: string;
};

/** One ticket plate on a board beside the road. */
export type Plate = { id: string; done: boolean; gap: string };

export type StopKind = 'mission' | 'value' | 'milestone' | 'qa' | 'vision';

export type Stop = {
  id: string;
  kind: StopKind;
  eyebrow: string;
  title: string;
  body: string;
  plates: Plate[];
  done: number;
  total: number;
};

/** Boards show the first plates; the panel lists every id. Keeps the 3D scene light. */
export const DISPLAY_CAP = 24;

const BOARD_FILE = 'https://github.com/veeresh-bikkaneti/TrueBalance/blob/main/docs/backlog/backlog.md';

export const boardLink = (id: string) => `${BOARD_FILE}#${id.toLowerCase()}-`;

const slug = (text: string) =>
  text
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-|-$/g, '')
    .slice(0, 48);

/**
 * The road, in order: mission, values, what has shipped, then each wave with a QA gate after it,
 * the owner decisions, everything marked Later, and the vision at the far end.
 */
export function buildStops(board: Board, mission: Mission, releases: Release[] = []): Stop[] {
  const plate = (id: string): Plate => {
    const row = board.byId.get(id);
    return { id, done: Boolean(row?.done), gap: row?.gap ?? '' };
  };
  const stop = (kind: StopKind, id: string, block: Block): Stop => ({
    id,
    kind,
    eyebrow: block.eyebrow,
    title: block.title,
    body: block.body,
    plates: [],
    done: 0,
    total: 0,
  });

  const stops: Stop[] = [stop('mission', 'mission', mission.mission)];
  mission.values.forEach((value, i) => stops.push(stop('value', `value-${i + 1}`, value)));

  const doneIds = board.rows.filter((row) => row.done).map((row) => row.id);
  const tags = releases.map((release) => `v${release.version}`).join(', ');
  stops.push({
    id: 'shipped',
    kind: 'milestone',
    eyebrow: 'Shipped',
    title: 'On main today',
    body: `${doneIds.length} of ${board.total} rows on the board are Done.${tags ? ` Released: ${tags}.` : ''}`,
    plates: doneIds.slice(0, DISPLAY_CAP).map(plate),
    done: doneIds.length,
    total: board.total,
  });

  const waves: string[] = [];
  for (const chunk of board.chunks) {
    if (chunk.wave === 'Now' || chunk.wave === 'Every wave') continue;
    if (!waves.includes(chunk.wave)) waves.push(chunk.wave);
  }

  for (const wave of waves) {
    for (const chunk of board.chunks.filter((entry) => entry.wave === wave)) {
      stops.push({
        id: slug(`${wave} ${chunk.title}`),
        kind: 'milestone',
        eyebrow: wave,
        title: chunk.title,
        body: `${chunk.done} of ${chunk.total} tickets done.${chunk.tickets.length ? '' : ' Counted by the board, not listed.'}`,
        plates: chunk.tickets.slice(0, DISPLAY_CAP).map(plate),
        done: chunk.done,
        total: chunk.total,
      });
    }
    if (/^Wave \d/.test(wave)) {
      stops.push({
        id: slug(`${wave} qa`),
        kind: 'qa',
        eyebrow: 'Gate',
        title: 'A QA round on the Windows exe',
        body: `The wave does not close until a black-box QA round passes on the Windows build: books off by $0.00, no P0, and the security checks green. Then the next wave opens.`,
        plates: [],
        done: 0,
        total: 0,
      });
    }
  }

  stops.push(stop('vision', 'vision', mission.vision));
  return stops;
}

export function overall(board: Board): { done: number; total: number; percent: number } {
  const percent = board.total ? Math.round((board.done / board.total) * 100) : 0;
  return { done: board.done, total: board.total, percent };
}
