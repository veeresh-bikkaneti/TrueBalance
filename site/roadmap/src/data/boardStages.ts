import type { Pull } from './loadSite';
import type { Row } from './parseBacklog';

/**
 * The five stages a ticket can show on the Tech board, worked out on the page from main's backlog
 * row and the pull request list. Pure: no fetch, no clock, no storage. The rule and its votes are
 * in docs/plans/b5-board-stages.md; the checks below run in the order that document settles.
 */
export const STAGES = ['New', 'In progress', 'PR', 'QA', 'Delivered'] as const;
export type Stage = (typeof STAGES)[number];

/** One ticket on the board, with the stage the page shows and the PR it is behind, if any. */
export type StagedRow = { row: Row; stage: Stage; pr: number | null };

/** The staged board. `live` is false when the pull list did not load and the backlog's own status was used. */
export type Staging = { live: boolean; items: StagedRow[] };

/** The fallback mapping: the backlog's own status, when no pull request list is on hand. */
const BACKLOG_STAGE: Record<string, Stage> = {
  Backlog: 'New',
  Ready: 'New',
  'In progress': 'In progress',
  'In review': 'PR',
  Done: 'Delivered',
};

/** A ticket id as a whole word, in any case: TD-03 never matches TD-038. */
const ID_IN_TEXT = /\b((?:FT|BG|TD)-\d+)\b/gi;
/** `part` or `partial` right after an id ("TD-038 part") or right before it ("part of TD-038"). */
const PART_AFTER = /^[ \t),;:(\u2013-]*part(?:ial)?\b/i;
const PART_BEFORE = /\bpart(?:ial)?(?:[ \t]+of)?[ \t(:\u2013-]*$/i;

type Mention = { id: string; partial: boolean };

/** Every id in a text, each with whether that occurrence is marked part. */
function mentions(text: string | null | undefined): Mention[] {
  if (!text) return [];
  return [...text.matchAll(ID_IN_TEXT)].map((match) => {
    const start = match.index ?? 0;
    const end = start + match[0].length;
    return {
      id: match[1].toUpperCase(),
      partial: PART_AFTER.test(text.slice(end)) || PART_BEFORE.test(text.slice(0, start)),
    };
  });
}

type Naming = { named: Set<string>; delivers: Set<string> };

/**
 * The ids a pull names (title, body, head branch), and the ids it can deliver. Only a title or
 * head-branch mention can deliver, so a body-only mention never does. A part mark on any title or
 * branch mention of an id keeps that id from being delivered by this pull.
 */
function namingOf(pull: Pull): Naming {
  const headline = [...mentions(pull.title), ...mentions(pull.headRef)];
  const named = new Set([...headline, ...mentions(pull.body)].map((mention) => mention.id));
  const blocked = new Set(headline.filter((mention) => mention.partial).map((mention) => mention.id));
  const delivers = new Set(headline.map((mention) => mention.id).filter((id) => !blocked.has(id)));
  return { named, delivers };
}

const isQa = (pull: Pull) => (pull.labels ?? []).some((label) => label.toLowerCase() === 'qa');
const newestNumber = (numbers: number[]): number | null => (numbers.length ? Math.max(...numbers) : null);
const newestOf = (pulls: Pull[]): number | null => newestNumber(pulls.map((pull) => pull.number));

/**
 * The stage of one ticket across every pull. Delivered is checked first, then QA, PR and In progress.
 * A Delivered row with no merged pull naming it links the newest PR its backlog evidence names.
 */
function stageOf(row: Row, pulls: { pull: Pull; naming: Naming }[]): StagedRow {
  const id = row.id.toUpperCase();
  const delivering = pulls.filter(({ pull, naming }) => pull.merged && naming.delivers.has(id)).map(({ pull }) => pull);
  if (row.done || delivering.length) return { row, stage: 'Delivered', pr: newestOf(delivering) ?? newestNumber(row.prs) };
  const open = pulls
    .filter(({ pull, naming }) => pull.state === 'open' && naming.named.has(id))
    .map(({ pull }) => pull);
  const qa = open.filter(isQa);
  if (qa.length) return { row, stage: 'QA', pr: newestOf(qa) };
  const ready = open.filter((pull) => !pull.draft);
  if (ready.length) return { row, stage: 'PR', pr: newestOf(ready) };
  if (open.length) return { row, stage: 'In progress', pr: newestOf(open) };
  return { row, stage: 'New', pr: null };
}

/**
 * Stage every row. `pulls` null means the pull list did not load: the backlog's own status is
 * mapped instead, and no PR is linked. An empty list is a live answer with every ticket New.
 */
export function stageRows(rows: Row[], pulls: Pull[] | null): Staging {
  if (!pulls) {
    const items = rows.map((row): StagedRow => ({
      row,
      stage: row.done ? 'Delivered' : (BACKLOG_STAGE[row.status] ?? 'New'),
      pr: row.done ? newestNumber(row.prs) : null,
    }));
    return { live: false, items };
  }
  const names = pulls.map((pull) => ({ pull, naming: namingOf(pull) }));
  return { live: true, items: rows.map((row) => stageOf(row, names)) };
}

/** The Product view's plain-words counts, one per stage. */
export function stageSentence(items: StagedRow[]): string {
  const count = (stage: Stage) => items.filter((item) => item.stage === stage).length;
  return [
    `${count('In progress')} in progress`,
    `${count('PR')} in PR`,
    `${count('QA')} in QA`,
    `${count('Delivered')} delivered`,
    `${count('New')} new`,
  ].join(', ');
}
