/// <reference types="vitest/config" />
import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

import { readBuildVersion } from './scripts/version.mjs'
import { shouldInlineAsset } from './src/shared/assets'

// https://vitejs.dev/config/
export default defineConfig({
  plugins: [react()],
  // The Settings About tab shows this. It is the release tag the build was made from.
  define: {
    __APP_VERSION__: JSON.stringify(readBuildVersion()),
  },
  build: {
    // A font inlined as a base64 data URL is blocked by the strict CSP (font-src 'self'),
    // so every font ships as its own file served from this app.
    assetsInlineLimit: (filePath: string, content: Uint8Array) => shouldInlineAsset(filePath, content.length),
  },
  server: {
    proxy: {
      '/api': {
        target: 'http://127.0.0.1:8080',
        // Keep the Host as localhost:5173 so the Development guard accepts it.
        changeOrigin: false,
      },
    },
  },
  test: {
    environment: 'jsdom',
    setupFiles: './src/test-setup.ts',
  },
})
