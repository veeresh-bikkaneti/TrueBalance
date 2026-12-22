import { readdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { describe, expect, it } from 'vitest';

// The Pages site is a project page served at /TrueBalance/, so a root-absolute URL points outside
// it and 404s. This guard fails on any `/...` href/src/url in the published docs.
const docs = resolve(process.cwd(), '../../docs');

const walk = (dir: string): string[] =>
  readdirSync(dir, { withFileTypes: true }).flatMap((entry) => {
    const path = join(dir, entry.name);
    return entry.isDirectory() ? walk(path) : [path];
  });

const urlOf = (match: RegExpMatchArray) => match[1] ?? match[2];
const offenders = (file: string) =>
  [
    ...readFileSync(file, 'utf8').matchAll(
      /(?:href|src)\s*=\s*"([^"]*)"|url=\s*([^"'\s;>]+)|url\(\s*['"]?([^'")\s]+)/g,
    ),
  ]
    .map((match) => match[1] ?? match[2] ?? match[3])
    .filter((url) => url.startsWith('/') && !url.startsWith('//'));

const pages = walk(docs).filter((file) => file.endsWith('.html'));
const shared = walk(join(docs, 'shared')).filter((file) => file.endsWith('.js'));

describe('every published link stays inside /TrueBalance/', () => {
  it('finds no root-absolute href, src or url in the docs pages and the shared include', () => {
    expect(pages.length).toBeGreaterThan(0);
    expect(shared.length).toBeGreaterThan(0);
    const found = [...pages, ...shared].flatMap((file) =>
      offenders(file).map((url) => `${file.slice(docs.length)}: ${url}`),
    );
    expect(found).toEqual([]);
  });
});
