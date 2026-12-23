import type { Board, Release } from './parseBacklog';
import { rollUp, type FeatureRoll } from './features';
import { overall } from './boardChart';
import { MONTHS, prettyDate, releaseKind, releaseLine, upcoming } from './wording';

export { overall, prettyDate };

export type Block = { eyebrow: string; title: string; body: string; sign: string };

/** One feature that works today, or is coming: what it does, why it helps, which demo tile to draw, its 3D sign line, and which board rows build it. */
export type Feature = { title: string; benefit: string; thumb: string; sign: string; rows?: string[] };

/** One promise on the home page, and the test that checks it, with the docs/trust.md lines that support it. */
export type TrustRow = { promise: string; check: string; source: string };

/**
 * The words on the road. One editable file: src/content/mission.json.
 * targetDate stays empty until the owner sets it; the road then shows "Date to be set" and
 * never invents a date. destinationReached is owner-only.
 */
export type Mission = {
  mission: Block;
  audience: Block;
  values: Block[];
  worksToday: Feature[];
  releaseHighlights: Record<string, string>;
  releaseSigns: Record<string, string>;
  waveGoals: Record<string, string>;
  waveDetails: Record<string, string>;
  waveSigns: Record<string, string>;
  stillImproving: Record<string, string>;
  vision: Block;
  home: { trust: TrustRow[] };
  targetDate: string;
  targetLabel: string;
  destinationReached: boolean;
  note: string;
};

/** The final destination: the owner's tentative date, a forecast from the current pace, and whether it is reached. */
export type Destination = {
  label: string;
  dateLine: string;
  forecast: string | null;
  reached: boolean;
};

/** The road, in order: mission, values, audience, what works today, each release, what's next, vision, destination. */
export type StopKind = 'mission' | 'audience' | 'value' | 'today' | 'milestone' | 'next' | 'vision' | 'destination';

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
  /** One short line for the 3D sign, 60 characters at most. */
  sign: string;
  /** Today stops: which demo tile the card draws. */
  thumb?: string;
  /** Today stops: the plain sentences for what is still being improved. */
  improving?: string[];
  /** Milestone stops: the release line, "Released December 20, 2026" or "Built, not yet published". */
  releaseLine?: string;
  /** The destination stop: the tentative date and the pace forecast. */
  destination?: Destination;
  /** Tech view only: the wave's ticket plates, carried with the state the board gives. */
  plates?: Plate[];
  done?: number;
  total?: number;
};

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

  return { label: mission.targetLabel, dateLine, forecast, reached: mission.destinationReached === true };
}

/**
 * The road, in order: mission, values, audience, what works today, each release as a milestone,
 * the waves still to do, the vision, and the final destination with the tentative date.
 * Counts, ticket IDs and PR links never appear in the Product text; the Tech view reads them from the board.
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
    sign: block.sign,
  });

  const stops: Stop[] = [stop('mission', 'mission', mission.mission)];
  mission.values.forEach((value, i) => stops.push(stop('value', `value-${i + 1}`, value)));
  stops.push(stop('audience', 'audience', mission.audience));

  const features: FeatureRoll[] = rollUp(mission.worksToday, board, mission.stillImproving);
  features.forEach((feature, i) =>
    stops.push({
      id: `today-${i + 1}`,
      kind: 'today',
      eyebrow: feature.status,
      title: feature.title,
      body: feature.benefit,
      sign: feature.sign,
      thumb: feature.thumb,
      improving: feature.improving,
    }),
  );

  // The road walks time forward: the milestones run oldest-first.
  const ordered = releases
    .slice()
    .sort((a, b) => (a.date < b.date ? -1 : a.date > b.date ? 1 : 0));
  ordered.forEach((release) =>
    stops.push({
      id: `release-${release.version}`,
      kind: 'milestone',
      eyebrow: releaseKind(release.version),
      title: `Version ${release.version}`,
      body: mission.releaseHighlights[release.version] ?? 'The release notes list what this version brought.',
      sign: mission.releaseSigns[release.version] ?? releaseLine(release),
      releaseLine: releaseLine(release),
    }),
  );

  upcoming(board, mission).forEach((wave, i) =>
    stops.push({
      id: `next-${i + 1}`,
      kind: 'next',
      eyebrow: "What's next",
      title: wave.goal,
      body: wave.detail,
      sign: mission.waveSigns[wave.wave] ?? '',
      // Carried for Tech view only; Product view never renders a plate or a count.
      plates: wave.tickets.map(plate),
      done: wave.done,
      total: wave.total,
    }),
  );

  stops.push(stop('vision', 'vision', mission.vision));
  const destination = destinationOf(mission, board, releases, now);
  stops.push({
    id: 'destination',
    kind: 'destination',
    eyebrow: 'Final destination',
    title: mission.targetLabel,
    body: mission.vision.title,
    sign: destination.dateLine,
    destination,
  });
  return stops;
}
