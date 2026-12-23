import { fromRoot, rootFrom } from '../data/root';

export { rootFrom } from '../data/root';

/** The page's own root, read from data-root on <html>. */
export function currentRoot(): string {
  return rootFrom(typeof document === 'undefined' ? null : document.documentElement.dataset.root);
}

/** A link to a path under the site root, relative to the page that asks: siteUrl('board/') on the home page is './board/'. */
export function siteUrl(path: string): string {
  return fromRoot(currentRoot(), path);
}
