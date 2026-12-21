export type RowKind = 'FT' | 'BG' | 'TD';

/** One line of docs/backlog/backlog.md: `- [ ] ID | Severity | Epic | Feature | Status | Seat | Gap | Evidence`. */
export type Row = {
  id: string;
  kind: RowKind;
  done: boolean;
  epic: string;
  feature: string;
  gap: string;
  later: boolean;
};

/** One row of the Roadmap table: a chunk of work, its tickets, and its count. */
export type Chunk = {
  wave: string;
  title: string;
  tickets: string[];
  done: number;
  total: number;
};

export type Board = {
  rows: Row[];
  byId: Map<string, Row>;
  chunks: Chunk[];
  done: number;
  total: number;
};

const ROW = /^- \[( |x|X)\] ((?:FT|BG|TD)-\d+) \|(.*)$/;
const CELLS = /^\|([^|]*)\|([^|]*)\|([^|]*)\|([^|]*)\|\s*$/;
const TICKET = /(?:FT|BG|TD)-\d+/g;
// The first cell of a Roadmap row. Other tables in the file have five columns and are skipped.
const WAVE = /^(Now|Later|Owner decisions|Every wave|Wave \d.*)$/;

/**
 * Parse the board and its Roadmap table. A row counts as done when its box is checked or its
 * status says Done, which is the rule .agent/scripts/roadmap_counts.py uses.
 */
export function parseBoard(md: string): Board {
  const rows: Row[] = [];
  const later: string[] = [];
  const chunks: Chunk[] = [];

  for (const line of md.split(/\r?\n/)) {
    const row = ROW.exec(line);
    if (row) {
      const field = row[3].split(' | ').map((part) => part.trim());
      const isLater = line.includes('Plan: Later');
      rows.push({
        id: row[2],
        kind: row[2].slice(0, 2) as RowKind,
        done: row[1] !== ' ' || field[3] === 'Done',
        epic: field[1] ?? '',
        feature: field[2] ?? '',
        gap: field[5] ?? '',
        later: isLater,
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
    chunks.push({ wave, title, tickets: listed, done: 0, total: listed.length });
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
    done: rows.filter((row) => row.done).length,
    total: rows.length,
  };
}

/** A released version, read from CHANGELOG.md headings like `## [1.0.1] - 2026-12-20`. */
export type Release = { version: string; date: string };

const RELEASE = /^##\s+\[(\d+\.\d+\.\d+)\](?:\s*-\s*(\S+))?/;

export function parseReleases(changelog: string): Release[] {
  const found: Release[] = [];
  for (const line of changelog.split(/\r?\n/)) {
    const match = RELEASE.exec(line.trim());
    if (match && !found.some((release) => release.version === match[1])) {
      found.push({ version: match[1], date: match[2] ?? '' });
    }
  }
  return found;
}
