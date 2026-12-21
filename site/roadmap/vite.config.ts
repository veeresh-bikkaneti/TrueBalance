import { defineConfig, type Plugin } from 'vitest/config';
import react from '@vitejs/plugin-react';
import { existsSync, readFileSync } from 'node:fs';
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

export default defineConfig({
  base: './',
  plugins: [react(), repoFiles()],
  server: { port: 5177 },
  build: {
    outDir: resolve(here, '../../docs/roadmap'),
    emptyOutDir: true,
    target: 'es2022',
  },
  test: {
    environment: 'jsdom',
    include: ['tests/**/*.test.{ts,tsx}'],
  },
});
