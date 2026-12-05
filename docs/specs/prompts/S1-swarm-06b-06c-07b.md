# TrueBalance prompt S1: run 06b, 06c and 07b as one swarm

Phase: P1 | Token cap: 295k in all (06b 100k, 06c 60k, 07b 120k, this launcher 15k) | Estimate: 210k | Seats: one mid-tier orchestrator plus the seats each prompt names
Depends on: **PR 51 merged.** 07b may start before that; 06b and 06c may not.

You are the orchestrator for three TrueBalance prompts that run at the same time. You write no feature code yourself. Each prompt is self-contained and sits beside this file: `07b-tax-maps-finish.md`, `06b-encrypted-vault.md`, `06c-pii-detector-gaps.md`.

## Steps

1. Run `git fetch origin` and `git log -1 origin/main`. If PR 51 is not in `main`, start 07b only, and tell Veeresh that 06b and 06c wait for the PR 51 merge.
2. Give each prompt its own git worktree, so no two builders share a checkout:
   - 07b: `git worktree add ../tb-07b origin/feat/tax-maps`, then work on `feat/tax-maps` (PR 50).
   - 06b: `git worktree add -b feat/pii-vault ../tb-06b origin/main`.
   - 06c: `git worktree add -b feat/pii-detector-gaps ../tb-06c origin/main`.
3. Start one builder per worktree, on the tier its prompt names, and hand it the whole prompt file and its worktree path. Each builder follows its own prompt's fences, budget, gates and report. Tell each builder that the other two run at the same time.
4. While they run, check each push against the fences in the prompts: a commit that edits a file another prompt owns is stopped and sent back to its builder. Nobody edits `Program.cs` except 06b and 07b, each in one block.
5. Keep a running total of tokens for all seats. Warn Veeresh at 80% of any one prompt's cap, and stop that builder before it passes its cap.

## Rules for every seat

- Draft PRs only, and never merge. Veeresh approves every merge, one PR at a time.
- Conventional Commits. No `Co-Authored-By` or AI trailer. No "Generated with" line.
- No rebase, no force push, no `git merge`. On a conflict, use the `-2` branch and cherry-pick rule in each prompt.
- Fake data only. Never load real statements, W-2s or W-9s: uploads stay unencrypted until 06b merges.
- Never name a vendor or model.

## Report back (pstack:teach + i-have-adhd)

One line per prompt: the PR link, head SHA and CI result (or "blocked" and why). Then the one decision you need from Veeresh, if any. End with one footer per prompt plus a total, in the form `Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`, writing "Data not available." for anything you can't measure.
