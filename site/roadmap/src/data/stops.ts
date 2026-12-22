import type { Board, Release } from './parseBacklog';

export type Block = { eyebrow: string; title: string; body: string };

/** One plain-words feature that works today: what it does, why it helps, which demo tile to draw, and which board rows build it. */
export type Feature = { title: string; benefit: string; thumb: string; rows?: string[] };

/**
 * The words on the road. One editable file: src/content/mission.json.
 * targetDate stays empty until the owner sets it; the road then shows "Date to be set" and
 * never invents a date.
 */
export type Mission = {
  mission: Block;
  values: Block[];
  worksToday: Feature[];
  releaseHighlights: Record<string, string>;
  waveGoals: Record<string, string>;
  vision: Block;
  targetDate: string;
  targetLabel: string;
  note: string;
};

/** The final destination: the owner's tentative date plus a forecast from the current pace. */
export type Destination = {
  label: string;
  dateLine: string;
  forecast: string | null;
};

/** The road, in order: values and mission, what works today, big milestones, what's next, vision, destination. */
export type StopKind = 'mission' | 'value' | 'today' | 'milestone' | 'next' | 'vision' | 'destination';

/**
 * One ticket plate on a board beside the road. Tech view only: the road in Product view
 * never renders one.
 */
export type Plate = { id: string; done: boolean; gap: string };

export type Stop = {
  id: string;
  kind: StopKind;
  eyebrow: string;
  title: string;
  body: string;
  /** Today stops: which demo tile the card draws. */
  thumb?: string;
  /** Milestone stops: the release date, from the releases data, never typed by hand. */
  date?: string;
  /** The destination stop: the tentative date and the pace forecast. */
  destination?: Destination;
  /** Tech view only: the wave's ticket plates, carried with the state the board gives. */
  plates?: Plate[];
  done?: number;
  total?: number;
};

const MONTHS = [
  'January', 'February', 'March', 'April', 'May', 'June',
  'July', 'August', 'September', 'October', 'November', 'December',
];

/** "2026-12-20" reads "December 20, 2026". Anything else is shown as the owner wrote it. */
export function prettyDate(iso: string): string {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(iso);
  if (!match) return iso;
  return `${MONTHS[Number(match[2]) - 1]} ${Number(match[3])}, ${match[1]}`;
}

/**
 * The final destination, from one editable field. An empty targetDate reads "Date to be set";
 * the forecast is computed from the pace of closed rows between the first dated release and now,
 * and always says it is a forecast, never a promise.
 */
export function destinationOf(mission: Mission, board: Board, releases: Release[], now: Date): Destination {
  const date = mission.targetDate.trim();
  const dateLine = date ? `Tentative: ${prettyDate(date)}` : 'Date to be set';

  let forecast: string | null = null;
  const dated = releases.map((release) => release.date).filter((value) => /^\d{4}-\d{2}-\d{2}$/.test(value));
  const remaining = board.total - board.done;
  if (dated.length && board.done > 0 && remaining > 0) {
    const start = Date.parse(`${dated.slice().sort()[0]}T00:00:00Z`);
    const weeks = Math.max(1, (now.getTime() - start) / 86400000 / 7);
    const eta = new Date(now.getTime() + (remaining / (board.done / weeks)) * 7 * 86400000);
    // The pace is shown in whole months. A forecast that lands inside the current month reads
    // as "now", so it rolls to the next month instead.
    const thisMonth = eta.getUTCMonth() === now.getUTCMonth() && eta.getUTCFullYear() === now.getUTCFullYear();
    const shown = thisMonth ? new Date(Date.UTC(now.getUTCFullYear(), now.getUTCMonth() + 1, 15)) : eta;
    forecast = `Forecast from current pace: around ${MONTHS[shown.getUTCMonth()]} ${shown.getUTCFullYear()}. A forecast, not a promise.`;
  }

  return { label: mission.targetLabel, dateLine, forecast };
}

/**
 * The road, in order: mission, values, what works today, each release as a big milestone,
 * the upcoming waves worded as goals, the vision, and the final destination with the tentative date.
 * Counts, ticket IDs and PR links never appear here; the tech view reads them from the board.
 */
export function buildStops(board: Board, mission: Mission, releases: Release[] = [], now: Date = new Date()): Stop[] {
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
  });

  const stops: Stop[] = [stop('mission', 'mission', mission.mission)];
  mission.values.forEach((value, i) => stops.push(stop('value', `value-${i + 1}`, value)));

  mission.worksToday.forEach((feature, i) =>
    stops.push({
      id: `today-${i + 1}`,
      kind: 'today',
      eyebrow: 'Works today',
      title: feature.title,
      body: feature.benefit,
      thumb: feature.thumb,
    }),
  );

  // The road walks time forward: the changelog is newest-first, so the milestones run oldest-first.
  const ordered = releases
    .slice()
    .sort((a, b) => (a.date && b.date ? (a.date < b.date ? -1 : a.date > b.date ? 1 : 0) : 0));
  ordered.forEach((release) =>
    stops.push({
      id: `release-${release.version}`,
      kind: 'milestone',
      eyebrow: 'Big milestone',
      title: `Version ${release.version}`,
      body:
        mission.releaseHighlights[release.version] ??
        'The release notes list what this version brought.',
      date: release.date ? prettyDate(release.date) : undefined,
    }),
  );

  const waves: string[] = [];
  for (const chunk of board.chunks) {
    if (chunk.wave === 'Now' || chunk.wave === 'Every wave') continue;
    if (!waves.includes(chunk.wave)) waves.push(chunk.wave);
  }
  for (const wave of waves) {
    const chunks = board.chunks.filter((chunk) => chunk.wave === wave);
    // R8 Phase C: Product view never shows plan notes. Strip ticket IDs, chunk numbers,
    // and sequencing words ("mockup", "build", "owner's OK", "before/after the ...") so
    // every Product line reads as a user goal, not a plan note.
    const plain = (title: string) =>
      title
        .replace(/^Chunk \d+\s+/i, '')
        .replace(/\b(?:FT|BG|TD)-\d+\b/g, '')
        .replace(/\b(?:mockup|build|owner's OK|owner OK)\b/gi, '')
        .replace(/\b(?:before|after)\s+the\s+[^,·]*/gi, '')
        .replace(/\s+/g, ' ')
        .replace(/^[,·\s-]+|[,·\s-]*$/, '')
        .trim();
    const titles = chunks.map((chunk) => plain(chunk.title)).filter(Boolean);
    const tickets = chunks.flatMap((chunk) => chunk.tickets);
    stops.push({
      id: `next-${waves.indexOf(wave) + 1}`,
      kind: 'next',
      eyebrow: "What's next",
      title: mission.waveGoals[wave] ?? titles[0] ?? wave,
      body: titles.join(' · '),
      // Carried for Tech view only; Product view never renders a plate or a count.
      plates: tickets.map(plate),
      done: tickets.filter((id) => board.byId.get(id)?.done).length,
      total: tickets.length,
    });
  }

  stops.push(stop('vision', 'vision', mission.vision));
  stops.push({
    id: 'destination',
    kind: 'destination',
    eyebrow: 'Final destination',
    title: mission.targetLabel,
    body: mission.vision.title,
    destination: destinationOf(mission, board, releases, now),
  });
  return stops;
}

export function overall(board: Board): { done: number; total: number; percent: number } {
  const percent = board.total ? Math.round((board.done / board.total) * 100) : 0;
  return { done: board.done, total: board.total, percent };
}
