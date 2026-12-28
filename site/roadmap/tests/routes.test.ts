import { existsSync, readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { describe, expect, it } from 'vitest';
import { GENERATED } from '../generated';
import { rootFrom } from '../src/data/root';

// Vitest runs from site/roadmap, so the repo's docs and the public folder are one step up.
const docs = resolve(process.cwd(), '../../docs');
const text = (file: string) => readFileSync(resolve(process.cwd(), file), 'utf8');

describe('the build owns only the generated paths', () => {
  it('lists exactly the paths the build rewrites', () => {
    expect([...GENERATED]).toEqual([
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
    ]);
  });

  it('covers none of the hand-written docs', () => {
    const handWritten = [
      'backlog', 'demo', 'adr', 'trust.md', 'README.md', 'mockups', 'shared', 'specs', 'audit',
      'privacy', 'privacy.md', 'architecture', 'research', 'archive', 'CHANGELOG.md', 'ledger.md',
    ];
    for (const name of handWritten) {
      const hit = GENERATED.some((path) => path === name || path.startsWith(`${name}/`) || name.startsWith(`${path}/`));
      expect(hit, name).toBe(false);
    }
  });

  it('never empties docs/ and keeps the generated list in the build plugin', () => {
    const config = text('vite.config.ts');
    expect(config).toMatch(/emptyOutDir:\s*false/);
    expect(config).not.toMatch(/emptyOutDir:\s*true/);
    expect(config).toContain("from './generated'");
  });

  it('keeps the docs/ tree the generated list is measured against', () => {
    expect(existsSync(resolve(docs, 'backlog/backlog.md'))).toBe(true);
  });
});

describe('the six entries', () => {
  const entries = [
    ['index.html', './', 'TrueBalance: free offline bookkeeping for Windows', ''],
    ['screens/index.html', '../', 'Screens - TrueBalance', 'screens/'],
    ['features/index.html', '../', 'Feature map - TrueBalance', 'features/'],
    ['board/index.html', '../', 'Board - TrueBalance', 'board/'],
    ['roadmap/index.html', '../', 'Roadmap - TrueBalance', 'roadmap/'],
    ['help/index.html', '../', 'Help - TrueBalance', 'help/'],
  ] as const;

  it.each(entries)('%s sets data-root, a unique title and the shared share card', (file, root, title, path) => {
    const html = text(file);
    expect(html).toMatch(new RegExp(`<html lang="en" data-root="${root.replace(/\./g, '\\.').replace(/\//g, '\\/')}">`));
    expect(html).toContain(`<title>${title}</title>`);
    expect(html).toMatch(/<meta name="description" content="[^"]{20,}">/);
    expect(html).toContain('property="og:title"');
    expect(html).toContain('property="og:description"');
    expect(html).toContain('property="og:type" content="website"');
    expect(html).toContain(`property="og:url" content="https://veeresh-bikkaneti.github.io/TrueBalance/${path}"`);
    expect(html).toContain('property="og:image" content="https://veeresh-bikkaneti.github.io/TrueBalance/share.png"');
    expect(html).toContain('property="og:image:width" content="1200"');
    expect(html).toContain('property="og:image:height" content="630"');
    expect(html).toContain('property="og:image:alt"');
    expect(html).toContain('name="twitter:card" content="summary_large_image"');
    expect(html).toContain(`<link rel="icon" type="image/svg+xml" href="${root}favicon.svg">`);
  });

  it('gives every entry a different title and description', () => {
    const titles = entries.map(([file]) => text(file).match(/<title>([^<]*)<\/title>/)?.[1]);
    const descriptions = entries.map(([file]) => text(file).match(/name="description" content="([^"]*)"/)?.[1]);
    expect(new Set(titles).size).toBe(entries.length);
    expect(new Set(descriptions).size).toBe(entries.length);
  });
});

describe('the old road pages redirect to the entries', () => {
  const redirects = [
    ['road.html', './'],
    ['board.html', '../board/'],
    ['map.html', '../features/'],
    ['demos.html', '../screens/'],
  ] as const;

  it.each(redirects)('public/roadmap/%s refreshes to %s', (file, target) => {
    const html = text(`public/roadmap/${file}`);
    expect(html).toContain(`<meta http-equiv="refresh" content="0; url=${target}">`);
    expect(html).toContain(`<link rel="canonical" href="${target}">`);
    expect(html).toContain(`<a href="${target}">`);
    expect(html).toMatch(/<title>[^<]+<\/title>/);
  });

  it('serves a 404 page that links the six pages with full URLs and no script', () => {
    const html = text('public/404.html');
    for (const path of ['', 'screens/', 'features/', 'board/', 'roadmap/', 'help/']) {
      expect(html).toContain(`https://veeresh-bikkaneti.github.io/TrueBalance/${path}`);
    }
    expect(html).not.toMatch(/<script/i);
    expect(html).toContain('light-dark(');
  });

  it('ships a favicon', () => {
    expect(text('public/favicon.svg')).toContain('<svg');
  });
});

describe('root helper', () => {
  it('falls back to the site root and accepts only relative roots', () => {
    expect(rootFrom(undefined)).toBe('./');
    expect(rootFrom('')).toBe('./');
    expect(rootFrom('../')).toBe('../');
    expect(rootFrom('./')).toBe('./');
    expect(rootFrom('https://example.com/')).toBe('./');
    expect(rootFrom('//evil.example/')).toBe('./');
  });
});
