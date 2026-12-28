/**
 * The paths, under docs/, that the build owns and rewrites. The build removes exactly these before
 * it writes, so nothing hand-written in docs/ (backlog, demo, adr, trust.md, shared, ...) is touched.
 * CI checks these same paths for drift.
 */
export const GENERATED = [
  'assets',
  'roadmap',
  'board',
  'features',
  'screens',
  'help',
  'shots',
  'index.html',
  '404.html',
  'favicon.svg',
  'share.png',
] as const;
