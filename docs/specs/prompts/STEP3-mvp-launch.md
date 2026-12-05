# TrueBalance step 3 launch: the Windows app MVP, in three waves

Decided 2026-11-28: the MVP is one Windows app. `TrueBalance.exe` runs the server on `127.0.0.1` and shows the screens in its own window. Docker and browser-only come later (S0.2 is parked).

Open `mockups/mvp-screens.html` from the zip in a browser first. Every screen story waits for your OK on its step of that mockup.

## Before wave 1

- Merge PR 62 (S0.1) and PR 64 (U1), each on its own yes in the TrueBalance task thread.
- Close draft PR 63 (old import screen) and draft PR 65 (old lock screen). Wave 2 rebuilds both on new branches. Ask in the thread if you want them closed for you.
- Then unzip, from the repo root (PowerShell):

```
git fetch origin
Expand-Archive <zip> .scratch\tb-prompts -Force
```

## Wave 1: the look and the lock, 2 sessions (140k caps)

```
git fetch origin
git worktree add .scratch/wt/S5.1.2 -b feat/ledger-theme origin/main
git worktree add .scratch/wt/S3.6.3 -b feat/local-server-lock origin/main
```

- Session 1: read `.scratch/tb-prompts/S5.1.2-ledger-theme.md` and follow it.
- Session 2: read `.scratch/tb-prompts/S3.6.3-local-server-lock.md` and follow it.

## Wave 2: the six screens, after S5.1.2 and S3.6.3 merge (460k caps)

Run at most three at a time. Start with the first three; start the next two as sessions finish.

```
git fetch origin
git worktree add .scratch/wt/S5.2.1 -b feat/setup-screen origin/main
git worktree add .scratch/wt/S3.3.1 -b feat/lock-screen-v2 origin/main
git worktree add .scratch/wt/S2.2.1 -b feat/folder-privacy-check origin/main
git worktree add .scratch/wt/S2.2.2 -b feat/sort-and-post origin/main
git worktree add .scratch/wt/S3.4.1 -b feat/vendor-tax-ids origin/main
```

- Session 3: `S5.2.1-setup-screen.md` (step 1, Set up books).
- Session 4: `S3.3.1-unlock-screen.md` (step 2, Lock).
- Session 5: `S2.2.1-import-screen.md` (steps 3 and 4, Choose a folder and Privacy check).
- Session 6: `S2.2.2-sort-and-post.md` (step 5, Sort and post).
- Session 7: `S3.4.1-vendor-tax-ids.md` (step 6, 1099 vendors).

Each session: read `.scratch/tb-prompts/<file>` and follow it.

## Wave 3: the Windows app, after S3.6.3 merges, best after wave 2 (110k cap)

```
git fetch origin
git worktree add .scratch/wt/S6.1.1 -b feat/windows-app origin/main
```

- Session 8: read `.scratch/tb-prompts/S6.1.1-windows-app.md` and follow it. It writes ADR 0012 and needs a Windows machine for its last check.

## Why they don't collide

- Only S3.6.3 edits `Program.cs` and `src/shared/api.ts`. Only S5.1.2 edits `src/shell/`, `src/shared/theme.css`, `index.html` and the fonts.
- Only U1 (merged first) edits `package.json` and the lock file. No story adds a package.
- Each screen is its own feature folder. New routes are endpoint modules. S3.3.1 puts its throttle in a new `Infrastructure/Throttle/` folder.
- Only S3.4.1 changes the database.
- No story writes `wiki/log.md`. Each puts its log line in the PR body. Hash-line conflicts are fixed with `wiki_lint.py --refresh`.

## Merge order

S5.1.2 and S3.6.3 first, then the wave 2 screens in any order, then S6.1.1. After each merge, use GitHub's "Update branch" on the open ones.
