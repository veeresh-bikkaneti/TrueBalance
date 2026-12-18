/** Injected by vite.config.ts at build time from the release tag. */
declare const __APP_VERSION__: string;

/**
 * The app version shown on the Settings About tab. A tag v1.0.0 gives 1.0.0.
 * A build with no release tag says so, and never borrows a release number.
 */
export const APP_VERSION = typeof __APP_VERSION__ === 'string' ? __APP_VERSION__ : '0.0.0-dev';
