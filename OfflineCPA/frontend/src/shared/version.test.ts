import { describe, expect, it } from 'vitest';

import { devVersion, parseTagVersion, readBuildVersion } from '../../scripts/version.mjs';

import { APP_VERSION } from './version';

const RELEASE_NUMBER = /^\d+\.\d+\.\d+$/;

describe('parseTagVersion', () => {
  it('turns a release tag into the version the app shows', () => {
    expect(parseTagVersion('v1.0.0')).toBe('1.0.0');
    expect(parseTagVersion('v12.34.56')).toBe('12.34.56');
  });

  it('refuses a tag that is not vMAJOR.MINOR.PATCH', () => {
    const refused = ['1.0.0', 'v1.0', 'v1.0.0.0', 'v1.0.0-rc1', 'release-1.0.0', 'v1.0.x', ''];

    for (const tag of refused) {
      expect(parseTagVersion(tag)).toBeNull();
    }
  });
});

describe('readBuildVersion', () => {
  it('takes the version from the tag the pipeline names', () => {
    expect(readBuildVersion({ env: { GITHUB_REF_NAME: 'v1.0.0' }, tag: 'v9.9.9' })).toBe('1.0.0');
    expect(readBuildVersion({ env: { TB_APP_VERSION: 'v2.3.4' } })).toBe('2.3.4');
  });

  it('takes the version from the tag that is checked out', () => {
    expect(readBuildVersion({ env: {}, tag: 'v1.0.0' })).toBe('1.0.0');
  });

  it('falls back to a dev label that is not a release number', () => {
    const version = readBuildVersion({ env: { GITHUB_REF_NAME: 'main' }, tag: 'nightly' });

    expect(version).toMatch(/^0\.0\.0-dev/);
    expect(version).not.toMatch(RELEASE_NUMBER);
    expect(devVersion('a1e45f6')).toBe('0.0.0-dev+a1e45f6');
    expect(devVersion(null)).toBe('0.0.0-dev');
  });
});

describe('APP_VERSION', () => {
  it('is the value the build injected, not a number copied into the source', () => {
    expect(APP_VERSION).not.toBe('0.1.0');
    expect(APP_VERSION.length).toBeGreaterThan(0);
  });
});
