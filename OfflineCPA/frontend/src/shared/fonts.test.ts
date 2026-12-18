import { describe, expect, it } from 'vitest';

import { shouldInlineAsset } from './assets';

/**
 * W1 item 3: the strict CSP allows fonts only from this app's own server
 * (`font-src 'self'`). A font inlined as a base64 data URL is blocked by that directive,
 * which is why the paper inbox drew blank dashes. The build must ship every font as a
 * file instead, and the CSP must stay strict: adding `data:` to font-src is not the fix.
 */
describe('the build asset rule', () => {
  it('never inlines a font, however small it is', () => {
    for (const extension of ['.woff2', '.woff', '.ttf', '.otf', '.eot']) {
      expect(shouldInlineAsset(`assets/geist-latin-400-normal-abc123${extension}`, 64), extension).toBe(false);
    }
  });

  it('still inlines the other small assets, and leaves big files as files', () => {
    expect(shouldInlineAsset('assets/vite-abc123.svg', 512)).toBe(true);
    expect(shouldInlineAsset('assets/paper-abc123.png', 8192)).toBe(false);
  });
});
