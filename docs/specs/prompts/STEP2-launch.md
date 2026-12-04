> Superseded on 2026-11-28 by `STEP3-mvp-launch.md` (Windows app MVP). Kept for the record; don't run it.

# TrueBalance step 2 launch: six sessions in two waves

Look at the screen mockup first: open `mockups/step2-screens.html` from the zip in a browser. S0.1 and U1 have no screens and can start now. Start S2.2.1 and S3.3.1 once you OK the mockup. Wave B starts once S0.1 merges.

## Wave A, from the repo root (PowerShell)

```
git fetch origin
Expand-Archive <zip> .scratch\tb-prompts -Force
git worktree add .scratch/wt/S0.1 -b chore/endpoint-modules origin/main
git worktree add .scratch/wt/U1 -b chore/frontend-tooling-upgrade origin/main
git worktree add .scratch/wt/S2.2.1 -b feat/import-screen origin/main
git worktree add .scratch/wt/S3.3.1 -b feat/unlock-screen origin/main
```

- Session 1: read `.scratch/tb-prompts/S0.1-endpoint-modules.md` and follow it.
- Session 2: read `.scratch/tb-prompts/U1-frontend-tooling-upgrade.md` and follow it.
- Session 3: read `.scratch/tb-prompts/S2.2.1-import-screen.md` and follow it.
- Session 4: read `.scratch/tb-prompts/S3.3.1-unlock-screen.md` and follow it.

## Wave B, after S0.1 merges

```
git fetch origin
git worktree add .scratch/wt/S3.4.1 -b feat/vendor-tax-ids origin/main
git worktree add .scratch/wt/S5.2.1 -b feat/setup-screen origin/main
```

- Session 5: read `.scratch/tb-prompts/S3.4.1-vendor-tax-ids.md` and follow it.
- Session 6: read `.scratch/tb-prompts/S5.2.1-setup-screen.md` and follow it.

## Why they don't collide

- Only S0.1 edits `Program.cs`. After it, routes add themselves as endpoint modules, and adapters already do.
- Only U1 edits `package.json` and the lock file; screen stories add no packages.
- Each screen is its own feature folder. S3.3.1 adds its throttle in new files and S3.4.1 changes the vault only by one `partial` keyword plus a new file.
- Only S3.4.1 changes the database.
- Only S0.1 writes `wiki/log.md`. Leftover hash-line conflicts are fixed with `wiki_lint.py --refresh`.

## Merge order

S0.1 first, then U1, then the rest in any order. After each merge, use GitHub's "Update branch" on the open ones.
