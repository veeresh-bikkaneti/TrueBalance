/**
 * The relative path from a page back to the site root, read from the page's data-root: './' on
 * the home page, '../' one folder down. Anything else (an absolute URL, a root-relative path, a
 * missing attribute) falls back to './', so every link stays inside the published site.
 */
const RELATIVE_ROOT = /^(?:\.\.\/)*(?:\.\/)?$/;

export function rootFrom(dataRoot: string | null | undefined): string {
  return dataRoot && RELATIVE_ROOT.test(dataRoot) ? dataRoot : './';
}

/** A file or folder path, from the site root, as a link from the page at `root`. */
export function fromRoot(root: string, path: string): string {
  return rootFrom(root) + path;
}
