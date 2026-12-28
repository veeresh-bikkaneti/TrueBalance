import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { dirname } from 'node:path';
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

// Every relative link in a published page must point at a file or folder that the build wrote.
const relativeLinks = (file: string) =>
  [...readFileSync(file, 'utf8').matchAll(/(?:href|src)\s*=\s*"([^"]*)"/g)]
    .map((match) => match[1])
    .filter((url) => url && !/^(?:[a-z][a-z0-9+.-]*:|\/\/|#)/i.test(url))
    .map((url) => url.split(/[?#]/)[0])
    .filter(Boolean);

describe('every relative link in the published pages resolves', () => {
  it('finds a file or folder for each href and src', () => {
    const published = pages.filter((file) => {
      // BG-249: rel keeps the OS separator, so normalize before matching — on Windows the
      // raw slice reads "board\index.html" and the folder regex below matched nothing.
      const rel = file.slice(docs.length + 1).replace(/\\/g, '/');
      return rel === 'index.html' || rel === '404.html' || /^(board|features|screens|roadmap|help|demo)\//.test(rel);
    });
    expect(published.length).toBeGreaterThan(5);
    const missing = published.flatMap((file) =>
      relativeLinks(file)
        .filter((url) => !existsSync(join(dirname(file), url)))
        .map((url) => `${file.slice(docs.length)}: ${url}`),
    );
    expect(missing).toEqual([]);
  });
});
