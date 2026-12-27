/**
 * BG-173 + BG-179 (decision 8): ONE inbox rule for "unimported", mirroring the
 * backend InboxRule.IsUnimported (OfflineCPA/src/Application/Papers/InboxRule.cs):
 * a paper is unimported until Add set its ready stage to done and its status to
 * Ready. Home, the inbox chips and counter, and Close the year all read this one
 * rule, so every surface agrees on what still needs a person.
 *
 * Keep this mirror in step with the backend rule: when InboxRule.IsUnimported
 * changes (for example to count a paper left out on purpose as handled), this
 * file changes in the same change.
 */
export interface InboxPaperLike {
  status: string;
  ready?: string;
  /** BG-179 backend half: "left out on purpose" is stored per paper, so the server agrees. */
  leftOutOnPurpose?: boolean;
}

/** True when the paper still needs a person: not left out on purpose, and its ready stage is not done or its status is not Ready. */
export function isUnimportedPaper(paper: InboxPaperLike): boolean {
  if (paper.leftOutOnPurpose === true) return false;
  return paper.ready !== 'done' || paper.status !== 'Ready';
}

export interface InboxBatchLike {
  status: 'queued' | 'staged' | 'failed';
  /** BG-209: the server puts a discarded batch back to Queued and counts the reset. */
  resetCount?: number;
}

/**
 * BG-209: a discarded statement batch is thrown away, not waiting. The server keeps the batch
 * as Queued with a reset count, so without this rule the list asks for work already discarded.
 */
export function isDiscardedBatch(batch: InboxBatchLike): boolean {
  return batch.status !== 'staged' && (batch.resetCount ?? 0) > 0;
}

export type BatchState = 'queued' | 'staged' | 'failed' | 'discarded' | 'done';

/**
 * BG-212: the words a batch's caption reads, in one place. Sort and post and the paper list both
 * read this map, so a batch thrown away can never read as work still waiting on one screen and not
 * the other. The state itself comes from isDiscardedBatch, the one rule above.
 */
export const BATCH_WORDS: Record<BatchState, string> = {
  queued: 'not read yet',
  staged: 'ready to sort',
  failed: 'could not be read',
  discarded: 'thrown away, nothing waiting',
  done: 'posted, nothing left to sort',
};

/** Which state a batch is in. BG-303: `waiting` is how many of its lines still need a person. */
export function batchState(status: 'queued' | 'staged' | 'failed', resetCount = 0, waiting?: number): BatchState {
  if (status === 'staged') return waiting === 0 ? 'done' : 'staged';
  if (isDiscardedBatch({ status, resetCount })) return 'discarded';
  if (status === 'failed') return 'failed';
  return 'queued';
}

/** The caption a person reads for one batch: extension and state words, from the one map. */
export function batchCaption(extension: string, status: 'queued' | 'staged' | 'failed', resetCount = 0, waiting?: number): string {
  return `${extension.replace('.', '').toUpperCase()}, ${BATCH_WORDS[batchState(status, resetCount, waiting)]}`;
}

/** BG-302: a batch still asks for a person when it is unread or has a line left to sort. */
export function isBatchWaiting(batch: InboxBatchLike & { waiting?: number }): boolean {
  const state = batchState(batch.status, batch.resetCount, batch.waiting);
  return state !== 'done' && state !== 'discarded';
}
