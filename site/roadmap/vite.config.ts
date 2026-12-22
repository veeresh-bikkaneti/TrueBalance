import { defineConfig, type Plugin } from 'vitest/config';
import react from '@vitejs/plugin-react';
import { copyFileSync, existsSync, readFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const docs = resolve(here, '../../docs');
const repo = resolve(here, '../..');

// A built page reads ../backlog/backlog.md, which is also what '/backlog/backlog.md' means from the
// dev server root. This serves the real files in dev, so dev and the published page read one text.
function repoFiles(): Plugin {
  return {
    name: 'roadmap-repo-files',
    configureServer(server) {
      server.middlewares.use((req, res, next) => {
        const path = /^\/(backlog\/backlog\.md|CHANGELOG\.md)$/.exec(req.url ?? '')?.[1];
        if (!path) return next();
        const file = resolve(path === 'CHANGELOG.md' ? repo : docs, path);
        if (!existsSync(file)) return next();
        res.setHeader('content-type', 'text/plain; charset=utf-8');
        res.end(readFileSync(file));
      });
    },
  };
}

// The built page reads ../CHANGELOG.md for the release dates (docs/CHANGELOG.md), so the build
// bundles the copy from the repo root there. (The live fetch of the releases endpoint replaces
// this fallback copy in the next step; the fallback stays for offline reads.)
function bundleChangelog(): Plugin {
  return {
    name: 'roadmap-bundle-changelog',
    apply: 'build',
    closeBundle() {
      const changelog = resolve(repo, 'CHANGELOG.md');
      if (existsSync(changelog)) copyFileSync(changelog, resolve(docs, 'CHANGELOG.md'));
    },
  };
}

export default defineConfig({
  base: './',
  plugins: [react(), repoFiles(), bundleChangelog()],
  server: { port: 5177 },
  build: {
    outDir: resolve(here, '../../docs/roadmap'),
    emptyOutDir: true,
    target: 'es2022',
    // One app, five entries: Home, Board, Feature map, Screens, Roadmap. Each shares the shell.
    rollupOptions: {
      input: {
        index: resolve(here, 'index.html'),
        board: resolve(here, 'board.html'),
        map: resolve(here, 'map.html'),
        demos: resolve(here, 'demos.html'),
        road: resolve(here, 'road.html'),
      },
    },
  },
  test: {
    environment: 'jsdom',
    include: ['tests/**/*.test.{ts,tsx}'],
  },
});
