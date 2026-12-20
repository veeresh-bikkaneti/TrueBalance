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
}

/** True when the paper still needs a person: its ready stage is not done, or its status is not Ready. */
export function isUnimportedPaper(paper: InboxPaperLike): boolean {
  return paper.ready !== 'done' || paper.status !== 'Ready';
}
