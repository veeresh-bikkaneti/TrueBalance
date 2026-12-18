// Types for version.mjs, so vite.config.ts and the tests can import it.

/** A tag such as v1.2.3 becomes 1.2.3. Anything else becomes null. */
export function parseTagVersion(tag: string | null): string | null;

/** The label a build carries when it was not built from a release tag. */
export function devVersion(sha: string | null): string;

/** The version this build carries. */
export function readBuildVersion(options?: {
  env?: Record<string, string | undefined>;
  tag?: string | null;
}): string;
