// The release tag is the one place the app version comes from. A build made on
// tag v1.0.0 carries 1.0.0. A build made anywhere else carries a dev label that
// cannot be mistaken for a release number.

import { execFileSync } from 'node:child_process';

const RELEASE_TAG = /^v(\d+)\.(\d+)\.(\d+)$/;

/**
 * Turn a release tag into the version the app shows.
 * Anything that is not vMAJOR.MINOR.PATCH is refused, so a stray tag or branch
 * name cannot become a version.
 */
export function parseTagVersion(tag) {
  if (typeof tag !== 'string') return null;
  const match = RELEASE_TAG.exec(tag.trim());
  return match === null ? null : `${match[1]}.${match[2]}.${match[3]}`;
}

/** The label a build carries when it was not built from a release tag. */
export function devVersion(sha) {
  return sha ? `0.0.0-dev+${sha}` : '0.0.0-dev';
}

function git(args) {
  try {
    return execFileSync('git', args, { encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] }).trim();
  } catch {
    return null;
  }
}

// The build runs under Node. Everywhere else there is no process, so the env is empty.
function nodeEnv() {
  return globalThis.process?.env ?? {};
}

/**
 * The version this build carries. The tag the pipeline names comes first
 * (TB_APP_VERSION or GITHUB_REF_NAME, both written as a tag such as v1.0.0),
 * then the tag that is checked out, then a dev label built from the short sha.
 */
export function readBuildVersion({ env = nodeEnv(), tag = null } = {}) {
  const named = parseTagVersion(env.TB_APP_VERSION || env.GITHUB_REF_NAME || '');
  if (named !== null) return named;
  const checkedOut = parseTagVersion(tag === null ? git(['describe', '--tags', '--exact-match', 'HEAD']) : tag);
  if (checkedOut !== null) return checkedOut;
  return devVersion(git(['rev-parse', '--short', 'HEAD']));
}
