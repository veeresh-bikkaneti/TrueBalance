/** Upload ids for step 4. Memory only: never the hash, storage, or a log. */
let ids: readonly string[] = [];

export function rememberUploads(next: readonly string[]) {
  ids = [...next];
}

export function rememberedUploads(): readonly string[] {
  return ids;
}

export function clearRememberedUploads() {
  ids = [];
}
