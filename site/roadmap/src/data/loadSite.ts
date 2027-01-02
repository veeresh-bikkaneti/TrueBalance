import { parseBoard, parseReleases, type Board, type Release } from './parseBacklog';
import { fromRoot, rootFrom } from './root';

/**
 * One shared data module for every page: the board, the releases and the pull requests, read
 * live from GitHub, with a copy bundled at build time as the fallback. Pages never call GitHub
 * themselves; they read this module's result.
 *
 * Unauthenticated GitHub REST: 60 requests per hour per IP
 * (source: https://docs.github.com/en/rest/using-the-rest-api/rate-limits-for-the-rest-api).
 * So the reads are cached: sessionStorage with a short TTL plus ETag revalidation, and the
 * rate-limit headers are read to know when to stop asking: a response that says
 * `x-ratelimit-remaining: 0` closes the gate until `x-ratelimit-reset`, and every read inside that
 * window serves the cached or bundled copy without touching the network. No token anywhere in the page.
 */

export type SourceKind = 'github' | 'cache' | 'bundled';

/** Where a piece of data came from, so the page can stamp "as of" honestly. */
/** `builtOn` is set only for the copy shipped with the site: the day it was published, or ''. */
export type Source = { kind: SourceKind; url: string; asOf: string; stale: boolean; builtOn?: string };

export type Pull = {
  number: number;
  title: string;
  state: 'open' | 'closed';
  merged: boolean;
  url: string;
  mergedAt: string | null;
  mergeCommitSha: string | null;
  /** The fields the board's stage rule reads. Optional, so a copy cached before they existed still parses. */
  draft?: boolean;
  labels?: string[];
  body?: string | null;
  headRef?: string | null;
};

export type SiteData = {
  board: Board;
  boardSource: Source;
  releases: Release[];
  releaseSource: Source;
  pulls: Pull[];
  pullSource: Source | null;
};

const REPO = 'veeresh-bikkaneti/TrueBalance';
export const BOARD_URL = `https://raw.githubusercontent.com/${REPO}/main/docs/backlog/backlog.md`;
export const RELEASES_URL = `https://api.github.com/repos/${REPO}/releases?per_page=20`;
export const PULLS_URL = `https://api.github.com/repos/${REPO}/pulls?state=all&per_page=100`;
/** The same files, bundled next to the page at build time. Read when GitHub is limited or offline. */
export const BUNDLED_BOARD = 'backlog/backlog.md';
export const BUNDLED_CHANGELOG = 'CHANGELOG.md';
/** A bundled file, resolved against the page's root, so one build serves every entry. */
const bundledUrl = (file: string) =>
  new URL(fromRoot(rootFrom(globalThis.document?.documentElement.dataset.root), file), location.href).href;
const TTL = 15 * 60 * 1000;
/** Where the spent budget is remembered, and how long after the reset before asking again. */
const LIMIT_KEY = 'tb.ratelimit';
const LIMIT_SLACK = 1000;
export const DATA_CACHE_KEYS = ['tb.board', 'tb.releases', 'tb.pulls', 'tb.pulls.v2', 'tb.changelog', 'tb.board.bundled'] as const;

/** Drop the cached data entries so the next load re-fetches from GitHub, keeping the rate-limit gate intact. */
export function dropSiteCache(io: Io = defaultIo()): void {
  for (const key of DATA_CACHE_KEYS) {
    try {
      io.storage.remove(key);
    } catch {
      // A blocked storage loses only the cache drop, never the page.
    }
  }
}

/** Epoch ms when the rate-limit gate opens again, or null when the gate is open. */
export function rateLimitResetAt(io: Io = defaultIo()): number | null {
  const until = closedUntil(io);
  return until > io.now() ? until : null;
}

type Entry = { at: number; etag?: string; body: string };

/** The outside world, in one interface, so tests can stand in for the network and the clock. */
export type Io = {
  fetch: typeof fetch;
  storage: {
    get(key: string): string | null;
    set(key: string, value: string): void;
    remove(key: string): void;
  };
  now(): number;
};

export const defaultIo = (): Io => ({
  fetch: (input, init) => fetch(input, init),
  storage: {
    get: (key) => sessionStorage.getItem(key),
    set: (key, value) => sessionStorage.setItem(key, value),
    remove: (key) => sessionStorage.removeItem(key),
  },
  now: () => Date.now(),
});

const asOf = (io: Io, at: number) => new Date(at).toISOString().slice(0, 10);

/**
 * When the network is closed: the millisecond the window resets, or 0 for open. GitHub sends the
 * reset in whole seconds since the epoch, and only on the endpoints that are limited.
 */
function closedUntil(io: Io): number {
  try {
    const raw = io.storage.get(LIMIT_KEY);
    const until = raw ? (JSON.parse(raw) as { until?: number }).until : 0;
    return typeof until === 'number' ? until : 0;
  } catch {
    return 0;
  }
}

/** Read the budget GitHub reports: nothing left closes the gate until the reset, anything left opens it. */
function noteLimit(io: Io, response: Response) {
  const remaining = response.headers.get('x-ratelimit-remaining');
  const reset = response.headers.get('x-ratelimit-reset');
  if (remaining === null || reset === null) return;
  const left = Number(remaining);
  const at = Number(reset);
  if (!Number.isFinite(left) || !Number.isFinite(at)) return;
  try {
    if (left > 0) io.storage.remove(LIMIT_KEY);
    else io.storage.set(LIMIT_KEY, JSON.stringify({ until: at * 1000 + LIMIT_SLACK }));
  } catch {
    // A blocked storage loses the gate, never the page.
  }
}

/**
 * GET a text resource through the cache: fresh sessionStorage entry short-circuits, an ETag
 * revalidates, 200 refreshes, and a limit or an outage falls back to the stale entry.
 */
export async function fetchText(
  url: string,
  key: string,
  io: Io,
): Promise<{ body: string | null; source: Source }> {
  const entry = readEntry(io, key);
  if (entry && io.now() - entry.at < TTL) {
    return { body: entry.body, source: { kind: 'cache', url, asOf: asOf(io, entry.at), stale: false } };
  }
  // The budget was reported spent: no request until the reset, so the copy on hand answers.
  if (closedUntil(io) > io.now()) {
    if (entry) {
      return { body: entry.body, source: { kind: 'cache', url, asOf: asOf(io, entry.at), stale: true } };
    }
    return { body: null, source: { kind: 'bundled', url, asOf: '', stale: true } };
  }
  const headers: Record<string, string> = {};
  if (entry?.etag) headers['If-None-Match'] = entry.etag;
  try {
    const response = await io.fetch(url, { headers, cache: 'no-store' });
    noteLimit(io, response);
    if (response.status === 304 && entry) {
      const at = io.now();
      writeEntry(io, key, { ...entry, at });
      return { body: entry.body, source: { kind: 'cache', url, asOf: asOf(io, at), stale: false } };
    }
    if (response.ok) {
      const body = await response.text();
      const etag = response.headers.get('ETag') ?? undefined;
      const at = io.now();
      writeEntry(io, key, { at, etag, body });
      return { body, source: { kind: 'github', url, asOf: asOf(io, at), stale: false } };
    }
  } catch {
    // A limit response, an outage or a blocked network falls through to the stale or bundled copy.
  }
  if (entry) {
    return { body: entry.body, source: { kind: 'cache', url, asOf: asOf(io, entry.at), stale: true } };
  }
  return { body: null, source: { kind: 'bundled', url, asOf: '', stale: true } };
}

/** GET a JSON resource the same way. */
export async function fetchJson<T>(
  url: string,
  key: string,
  io: Io,
): Promise<{ body: T | null; source: Source }> {
  const text = await fetchText(url, key, io);
  if (text.body === null) return { body: null, source: text.source };
  try {
    return { body: JSON.parse(text.body) as T, source: text.source };
  } catch {
    return { body: null, source: { ...text.source, stale: true } };
  }
}

function readEntry(io: Io, key: string): Entry | null {
  try {
    const raw = io.storage.get(key);
    return raw ? (JSON.parse(raw) as Entry) : null;
  } catch {
    return null;
  }
}

function writeEntry(io: Io, key: string, entry: Entry) {
  try {
    io.storage.set(key, JSON.stringify(entry));
  } catch {
    // A full or blocked storage loses its cache, never its page.
  }
}

/** A GitHub release, trimmed to what the pages show. Optional fields are read defensively. */
export type GithubRelease = {
  tag_name: string;
  published_at: string | null;
  draft?: boolean;
  prerelease?: boolean;
  html_url?: string;
  assets?: { name: string }[];
};

/** The one published release the pages link to: a state, never a guess. */
export type Publication =
  | { state: 'published'; url: string; version: string }
  | { state: 'none' }
  | { state: 'unknown' };

export const REPO_PAGE = `https://github.com/${REPO}`;
export const RELEASES_PAGE = `${REPO_PAGE}/releases`;
export const TRUST_PAGE = `${REPO_PAGE}/blob/main/docs/trust.md`;
const EXE = 'TrueBalance.exe';

/** A release GitHub shows as public: not a draft, not a prerelease, tagged v<digit>. */
function isPublic(release: GithubRelease): boolean {
  return (
    Boolean(release) &&
    typeof release.tag_name === 'string' &&
    !release.draft &&
    !release.prerelease &&
    /^v\d/.test(release.tag_name)
  );
}

/**
 * The newest public release, when the request answered. No list (a failed or limited request
 * with no copy) is unknown; an empty or all-draft list is none; a newest public release without
 * the exe is unknown, since it cannot be downloaded.
 */
export function publicationOf(list: GithubRelease[] | null): Publication {
  if (!Array.isArray(list)) return { state: 'unknown' };
  const newest = list
    .filter(isPublic)
    .sort((a, b) => (b.published_at ?? '').localeCompare(a.published_at ?? ''))[0];
  if (!newest) return { state: 'none' };
  if (!(newest.assets ?? []).some((asset) => asset?.name === EXE)) return { state: 'unknown' };
  const url = typeof newest.html_url === 'string' && newest.html_url.startsWith(`${REPO_PAGE}/`) ? newest.html_url : RELEASES_PAGE;
  return { state: 'published', url, version: newest.tag_name.slice(1) };
}

/**
 * The changelog's versions plus GitHub's public releases. A version is published only when GitHub
 * shows it public, and then carries GitHub's date. Drafts never appear.
 */
export function releasesOf(list: GithubRelease[] | null, changelog: Release[]): Release[] {
  const merged: Release[] = changelog.map((release) => ({ ...release, published: false }));
  for (const release of Array.isArray(list) ? list : []) {
    if (!isPublic(release)) continue;
    const version = release.tag_name.slice(1);
    const githubDate = (release.published_at ?? '').slice(0, 10);
    const date = /^\d{4}-\d{2}-\d{2}$/.test(githubDate) ? githubDate : '';
    const found = merged.find((item) => item.version === version);
    if (found) {
      found.published = true;
      found.date = date || found.date;
    } else {
      merged.push({ version, date, published: true });
    }
  }
  return merged;
}

/** A GitHub pull request, trimmed to what the Tech view links. */
export type GithubPull = {
  number: number;
  title: string;
  state: string;
  merged_at: string | null;
  merge_commit_sha: string | null;
  html_url: string;
  draft?: boolean;
  labels?: { name: string }[];
  body?: string | null;
  head?: { ref: string };
};

export function pullsFromGithub(list: GithubPull[] | null): Pull[] {
  return (list ?? []).map((pull) => ({
    number: pull.number,
    title: pull.title,
    state: pull.state === 'open' ? 'open' : 'closed',
    merged: Boolean(pull.merged_at),
    url: pull.html_url,
    mergedAt: pull.merged_at,
    mergeCommitSha: pull.merge_commit_sha,
    draft: Boolean(pull.draft),
    labels: (pull.labels ?? []).map((label) => label.name),
    body: pull.body ?? null,
    headRef: pull.head?.ref ?? null,
  }));
}

export type Loaded = {
  board: Board;
  boardSource: Source;
  releases: Release[];
  releaseSource: Source;
  publication: Publication;
  pulls: Pull[];
  pullSource: Source | null;
};

/**
 * Load everything the pages need, in parallel, each piece falling back on its own:
 * the board file from main, the releases from the releases endpoint, the pulls from the pulls
 * endpoint. The bundled copies next to the page are the fallback for each.
 */
export async function loadSiteData(io: Io = defaultIo()): Promise<Loaded> {
  const [board, releases, pulls, changelog] = await Promise.all([
    fetchText(BOARD_URL, 'tb.board', io),
    fetchJson<GithubRelease[]>(RELEASES_URL, 'tb.releases', io),
    fetchJson<GithubPull[]>(PULLS_URL, 'tb.pulls.v2', io),
    fetchText(bundledUrl(BUNDLED_CHANGELOG), 'tb.changelog', io).catch(() => ({ body: null, source: null })),
  ]);

  let parsed: Board | null = board.body ? parseBoard(board.body) : null;
  let boardSource = board.source;
  // The bundled copy next to the page: same text, shipped with the build.
  if (!parsed || !parsed.rows.length) {
    // Pages dates the copy with Last-Modified, read off the request this page makes anyway.
    let modified = '';
    const dated: Io = {
      ...io,
      fetch: async (...args) => {
        const response = await io.fetch(...args);
        modified = response.headers.get('last-modified') ?? modified;
        return response;
      },
    };
    const copy = await fetchText(bundledUrl(BUNDLED_BOARD), 'tb.board.bundled', dated).catch(() => ({ body: null, source: board.source }));
    parsed = copy.body ? parseBoard(copy.body) : null;
    const day = Date.parse(modified);
    const builtOn = Number.isNaN(day) ? '' : new Date(day).toISOString().slice(0, 10);
    if (parsed?.rows.length) boardSource = { ...copy.source, stale: true, builtOn };
  }
  if (!parsed || !parsed.rows.length) {
    throw new Error('the board did not load, from GitHub or from the bundled copy');
  }

  const changelogReleases = changelog.body ? parseReleases(changelog.body) : [];

  return {
    board: parsed,
    boardSource,
    releases: releasesOf(releases.body, changelogReleases),
    releaseSource: releases.body
      ? releases.source
      : { kind: 'bundled', url: bundledUrl(BUNDLED_CHANGELOG), asOf: '', stale: true },
    publication: publicationOf(releases.body),
    pulls: pullsFromGithub(pulls.body),
    pullSource: pulls.body ? pulls.source : null,
  };
}
