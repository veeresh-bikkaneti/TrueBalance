import { defineConfig, type Plugin } from 'vitest/config';
import react from '@vitejs/plugin-react';
import { copyFileSync, existsSync, readFileSync, rmSync } from 'node:fs';
import { dirname, extname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { GENERATED } from './generated';

const here = dirname(fileURLToPath(import.meta.url));
const docs = resolve(here, '../../docs');
const repo = resolve(here, '../..');
const TYPES: Record<string, string> = {
  '.html': 'text/html; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.md': 'text/plain; charset=utf-8',
  '.svg': 'image/svg+xml',
};

// A built page reads ../backlog/backlog.md, which is also what '/backlog/backlog.md' means from the
// dev server root. This serves the real files in dev, so dev and the published page read one text.
function repoFiles(): Plugin {
  return {
    name: 'roadmap-repo-files',
    configureServer(server) {
      server.middlewares.use((req, res, next) => {
        const path = /^\/(backlog\/backlog\.md|CHANGELOG\.md)$/.exec(req.url ?? '')?.[1];
        if (path) {
          const file = resolve(path === 'CHANGELOG.md' ? repo : docs, path);
          if (!existsSync(file)) return next();
          res.setHeader('content-type', 'text/plain; charset=utf-8');
          res.end(readFileSync(file));
          return;
        }
        // The screen demos and the shared header are plain files in docs/: serve them as the
        // published site does, so a link from a demo works the same in dev.
        const plain = /^\/(demo|shared)\/[^?#]+$/.exec(req.url ?? '')?.[0];
        if (!plain) return next();
        const file = resolve(docs, plain.slice(1).split('?')[0]);
        if (!file.startsWith(docs) || !existsSync(file)) return next();
        res.setHeader('content-type', TYPES[extname(file)] ?? 'application/octet-stream');
        res.end(readFileSync(file));
      });
    },
  };
}

// A build owns only the GENERATED paths under docs/: they are removed before the write, so the
// entries, the redirects and the favicon come out fresh. Everything else in docs/ is left alone.
function cleanGenerated(): Plugin {
  return {
    name: 'roadmap-clean-generated',
    apply: 'build',
    buildStart() {
      for (const path of GENERATED) rmSync(resolve(docs, path), { recursive: true, force: true });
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
  plugins: [react(), repoFiles(), cleanGenerated(), bundleChangelog()],
  // The Help page reads the app's own articles, which sit outside this folder.
  server: { port: 5177, fs: { allow: [here, resolve(repo, 'OfflineCPA/frontend/src/features/help/content')] } },
  build: {
    outDir: docs,
    // Never empty docs/: it holds the hand-written docs. cleanGenerated removes only what it owns.
    emptyOutDir: false,
    target: 'es2022',
    // One app, six entries: Home, Board, Feature map, Screens, Roadmap, Help. Each shares the shell.
    rollupOptions: {
      input: {
        index: resolve(here, 'index.html'),
        board: resolve(here, 'board/index.html'),
        features: resolve(here, 'features/index.html'),
        screens: resolve(here, 'screens/index.html'),
        roadmap: resolve(here, 'roadmap/index.html'),
        help: resolve(here, 'help/index.html'),
      },
    },
  },
  test: {
    environment: 'jsdom',
    setupFiles: ['tests/setup.ts'],
    include: ['tests/**/*.test.{ts,tsx}'],
  },
});
