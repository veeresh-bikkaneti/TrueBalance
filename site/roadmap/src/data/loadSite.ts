import { parseBoard, parseReleases, type Board, type Release } from './parseBacklog';

/**
 * One shared data module for every page: the board, the releases and the pull requests, read
 * live from GitHub, with a copy bundled at build time as the fallback. Pages never call GitHub
 * themselves; they read this module's result.
 *
 * Unauthenticated GitHub REST: 60 requests per hour per IP
 * (source: https://docs.github.com/en/rest/using-the-rest-api/rate-limits-for-the-rest-api).
 * So the reads are cached: sessionStorage with a short TTL plus ETag revalidation, and the
 * rate-limit headers are read to know when to stop asking. No token anywhere in the page.
 */

export type SourceKind = 'github' | 'cache' | 'bundled';

/** Where a piece of data came from, so the page can stamp "as of" honestly. */
export type Source = { kind: SourceKind; url: string; asOf: string; stale: boolean };

export type Pull = {
  number: number;
  title: string;
  state: 'open' | 'closed';
  merged: boolean;
  url: string;
  mergedAt: string | null;
  mergeCommitSha: string | null;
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
export const PULLS_URL = `https://api.github.com/repos/${REPO}/pulls?state=all&per_page=60`;
/** The same files, bundled next to the page at build time. Read when GitHub is limited or offline. */
export const BUNDLED_BOARD = '../backlog/backlog.md';
export const BUNDLED_CHANGELOG = '../CHANGELOG.md';
const TTL = 15 * 60 * 1000;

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
  const headers: Record<string, string> = {};
  if (entry?.etag) headers['If-None-Match'] = entry.etag;
  try {
    const response = await io.fetch(url, { headers, cache: 'no-store' });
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

/** A GitHub release, trimmed to what the pages show. */
export type GithubRelease = { tag_name: string; published_at: string | null };

export function releasesFromGithub(list: GithubRelease[] | null, fallback: Release[]): { releases: Release[]; fromGithub: boolean } {
  const fromApi = (list ?? [])
    .filter((release) => /^v\d/.test(release.tag_name))
    .map((release) => ({
      version: release.tag_name.slice(1),
      date: (release.published_at ?? '').slice(0, 10),
    }))
    .filter((release) => /^\d{4}-\d{2}-\d{2}$/.test(release.date));
  if (fromApi.length) return { releases: fromApi, fromGithub: true };
  return { releases: fallback, fromGithub: false };
}

/** A GitHub pull request, trimmed to what the Tech view links. */
export type GithubPull = {
  number: number;
  title: string;
  state: string;
  merged_at: string | null;
  merge_commit_sha: string | null;
  html_url: string;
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
  }));
}

export type Loaded = {
  board: Board;
  boardSource: Source;
  releases: Release[];
  releaseSource: Source;
  fromGithubReleases: boolean;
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
    fetchJson<GithubPull[]>(PULLS_URL, 'tb.pulls', io),
    fetchText(new URL(BUNDLED_CHANGELOG, location.href).href, 'tb.changelog', io).catch(() => ({ body: null, source: null })),
  ]);

  let parsed: Board | null = board.body ? parseBoard(board.body) : null;
  let boardSource = board.source;
  // The bundled copy next to the page: same text, shipped with the build.
  if (!parsed || !parsed.rows.length) {
    const bundled = await fetchText(new URL(BUNDLED_BOARD, location.href).href, 'tb.board.bundled', io).catch(() => ({ body: null, source: board.source }));
    parsed = bundled.body ? parseBoard(bundled.body) : null;
    if (parsed?.rows.length) boardSource = { ...bundled.source, stale: true };
  }
  if (!parsed || !parsed.rows.length) {
    throw new Error('the board did not load, from GitHub or from the bundled copy');
  }

  const fallbackReleases = changelog.body ? parseReleases(changelog.body) : [];
  const github = releasesFromGithub(releases.body, fallbackReleases);

  return {
    board: parsed,
    boardSource,
    releases: github.releases,
    releaseSource: github.fromGithub
      ? releases.source
      : { kind: 'bundled', url: BUNDLED_CHANGELOG, asOf: changelog.body ? '' : '', stale: !github.fromGithub },
    fromGithubReleases: github.fromGithub,
    pulls: pullsFromGithub(pulls.body),
    pullSource: pulls.body ? pulls.source : null,
  };
}
