export type RowKind = 'FT' | 'BG' | 'TD';

/** The app a row is for. A row whose gap text starts "Android:" is an Android row; every other row is Windows. */
export type Platform = 'Windows' | 'Android';

/** One line of docs/backlog/backlog.md: `- [ ] ID | Severity | Epic | Feature | Status | Seat | Gap | Evidence`. */
export type Row = {
  id: string;
  kind: RowKind;
  done: boolean;
  severity: string;
  epic: string;
  feature: string;
  status: string;
  seat: string;
  gap: string;
  /** The evidence column, verbatim: it is where the closing PR is named. */
  evidence: string;
  /** Every PR number named in the evidence column, for the Tech view links. */
  prs: number[];
  later: boolean;
  platform: Platform;
};

/** One row of the Roadmap table: a chunk of work, its tickets, and its count. */
export type Chunk = {
  wave: string;
  title: string;
  tickets: string[];
  done: number;
  total: number;
  /** True on the one chunk that lists no tickets because it stands for every Done row on the board. */
  everyDone: boolean;
};

/** One line of the Epics table: `| E1 Trust and release | Now | F1.1 ... · F1.2 ... |`. */
export type Epic = { name: string; horizon: string; feats: string[] };

/** One line of the Demo screens table: `| D1 Name | demo/page.html | screens | tickets |`. */
export type Demo = { id: string; name: string; page: string; screens: string[]; tickets: string[] };

export type Board = {
  rows: Row[];
  byId: Map<string, Row>;
  chunks: Chunk[];
  epics: Epic[];
  demos: Demo[];
  done: number;
  total: number;
};

const ROW = /^- \[( |x|X)\] ((?:FT|BG|TD)-\d+) \|(.*)$/;
const CELLS = /^\|([^|]*)\|([^|]*)\|([^|]*)\|([^|]*)\|\s*$/;
const TICKET = /(?:FT|BG|TD)-\d+/g;
const PR = /\bPR (\d+)\b|#(\d{2,6})\b/g;
// The first cell of a Roadmap row. Other tables in the file have five columns and are skipped.
const WAVE = /^(Now|Later|Owner decisions|Every wave|Wave \d.*)$/;
const EPIC = /^\|\s*(E\d+ [^|]+?)\s*\|\s*(Now|Next|Later)\s*\|\s*([^|]+?)\s*\|\s*$/;
const DEMO = /^\|\s*(D\d+) ([^|]+?)\s*\|\s*(demo\/[a-z0-9-]+\.html)\s*\|\s*([^|]+?)\s*\|\s*([^|]+?)\s*\|\s*$/;

/** Every PR number named in a line of evidence: "PR 174", "#182". */
export function evidencePrs(evidence: string): number[] {
  const found: number[] = [];
  for (const match of evidence.matchAll(PR)) {
    const n = Number(match[1] ?? match[2]);
    if (!found.includes(n)) found.push(n);
  }
  return found;
}

/**
 * Parse the board and its Roadmap table. A row counts as done when its box is checked or its
 * status says Done, which is the rule .agent/scripts/roadmap_counts.py uses.
 */
export function parseBoard(md: string): Board {
  const rows: Row[] = [];
  const later: string[] = [];
  const chunks: Chunk[] = [];
  const epics: Epic[] = [];
  const demos: Demo[] = [];

  for (const line of md.split(/\r?\n/)) {
    const epic = EPIC.exec(line.trim());
    if (epic) {
      epics.push({ name: epic[1], horizon: epic[2], feats: epic[3].split(' · ').map((part) => part.trim()) });
      continue;
    }
    const demo = DEMO.exec(line.trim());
    if (demo) {
      demos.push({
        id: demo[1],
        name: demo[2],
        page: demo[3],
        screens: demo[4].split(' · ').map((part) => part.trim()),
        tickets: demo[5].split(' · ').map((part) => part.trim()).filter((ticket) => /^FT-\d+$/.test(ticket)),
      });
      continue;
    }
    const row = ROW.exec(line);
    if (row) {
      const field = row[3].split(' | ').map((part) => part.trim());
      const isLater = line.includes('Plan: Later');
      const evidence = field.slice(6).join(' | ');
      rows.push({
        id: row[2],
        kind: row[2].slice(0, 2) as RowKind,
        done: row[1] !== ' ' || field[3] === 'Done',
        severity: field[0] ?? '',
        epic: field[1] ?? '',
        feature: field[2] ?? '',
        status: field[3] ?? '',
        seat: field[4] ?? '',
        gap: field[5] ?? '',
        evidence,
        prs: evidencePrs(evidence),
        later: isLater,
        platform: (field[5] ?? '').startsWith('Android:') ? 'Android' : 'Windows',
      });
      if (isLater) later.push(row[2]);
      continue;
    }

    const cells = CELLS.exec(line.trim());
    if (!cells) continue;
    const wave = cells[1].trim();
    const title = cells[2].trim();
    if (!WAVE.test(wave)) continue;
    const listed = (cells[3].match(TICKET) ?? []).length ? (cells[3].match(TICKET) as string[]) : cells[3].trim() === 'Plan: Later' ? later : [];
    chunks.push({ wave, title, tickets: listed, done: 0, total: listed.length, everyDone: /^every Done row/i.test(cells[3].trim()) });
  }

  const byId = new Map(rows.map((row) => [row.id, row]));
  for (const chunk of chunks) {
    chunk.done = chunk.tickets.filter((id) => byId.get(id)?.done).length;
    chunk.total = chunk.tickets.length;
  }

  return {
    rows,
    byId,
    chunks,
    epics,
    demos,
    done: rows.filter((row) => row.done).length,
    total: rows.length,
  };
}

/**
 * A released version, read from CHANGELOG.md headings like `## [1.0.1] - 2026-12-20`. The changelog
 * alone never says a version is published; loadSite sets `published` from GitHub.
 */
export type Release = { version: string; date: string; published: boolean };

const RELEASE = /^##\s+\[(\d+\.\d+\.\d+)\](?:\s*-\s*(\S+))?/;

export function parseReleases(changelog: string): Release[] {
  const found: Release[] = [];
  for (const line of changelog.split(/\r?\n/)) {
    const match = RELEASE.exec(line.trim());
    if (match && !found.some((release) => release.version === match[1])) {
      found.push({ version: match[1], date: match[2] ?? '', published: false });
    }
  }
  return found;
}
