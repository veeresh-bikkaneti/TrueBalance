# TrueBalance step 1 launch: run S5.1.1, S3.4.2 and S3.3.2 side by side

## Update 2026-11-27 10 PM CT

S3.4.2 merged (PR 54). S5.1.1 is in review (PR 55). S3.3.2 stopped at its cap, so it is split. Run only this now, from the repo root:

```
git fetch origin
git worktree add .scratch/wt/S3.3.2a -b feat/vault-envelope-key origin/main
```

Then one session: read `.scratch/tb-prompts/S3.3.2a-vault-envelope-key.md` and follow it. After it merges, do the same for S3.3.2b (`feat/vault-recovery-code`, `.scratch/wt/S3.3.2b`). Never run S3.3.2a and S3.3.2b side by side: they change the same vault files.

The first run's worktree `.scratch/wt/S3.3.2` can go once nothing in it is worth keeping: `git worktree remove --force .scratch/wt/S3.3.2`.

## Original launch (done)

Story lanes board, Step 1. Three agent sessions, three worktrees, three draft PRs. Total caps 220k counted, estimates 140k.

## Once, from the repo root (PowerShell)

```
git fetch origin
Expand-Archive <zip> .scratch\tb-prompts -Force
git worktree add .scratch/wt/S5.1.1 -b feat/app-shell origin/main
git worktree add .scratch/wt/S3.4.2 -b feat/use-case-masking origin/main
git worktree add .scratch/wt/S3.3.2 -b feat/vault-recovery origin/main
```

## Then one session per story, each started from the repo root

- Session 1: read `.scratch/tb-prompts/S5.1.1-app-shell.md` and follow it.
- Session 2: read `.scratch/tb-prompts/S3.4.2-use-case-masking.md` and follow it.
- Session 3: read `.scratch/tb-prompts/S3.3.2-vault-recovery.md` and follow it.

## Why they don't collide

- S5.1.1 touches only the frontend and the CI frontend job. S3.4.2 touches only the ledger use cases, their endpoint file and `PiiPolicy`. S3.3.2 touches only the vault. None changes the database or `Program.cs`.
- No story edits `wiki/log.md` or `wiki/index.md`; each puts its log line in its PR body.
- Merge them in any order. After each merge, use GitHub's "Update branch" on the others.

## After all three merge

Step 2 (S3.4.1, S2.2.1, S3.3.1, S5.2.1) starts, and the three wiki log lines go in with the first step 2 story.
