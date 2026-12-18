/**
 * Which build assets may be inlined as a base64 data URL.
 *
 * Nothing that the strict CSP's `font-src 'self'` governs may be inlined: the small
 * woff/woff2 subsets are under Vite's 4 kB default, and a data: font is blocked by that
 * directive, so the papers screen drew blank icons. Everything else keeps the default.
 *
 * `build.assetsInlineLimit` in vite.config.ts is the only caller.
 */
const INLINE_LIMIT_BYTES = 4096;
const NEVER_INLINE = ['.woff2', '.woff', '.ttf', '.otf', '.eot'];

export function shouldInlineAsset(filePath: string, contentLength: number): boolean {
  const lower = filePath.toLowerCase();
  if (NEVER_INLINE.some((extension) => lower.endsWith(extension))) {
    return false;
  }
  return contentLength < INLINE_LIMIT_BYTES;
}
