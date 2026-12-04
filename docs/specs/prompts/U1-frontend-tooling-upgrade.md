# TrueBalance story U1: upgrade the frontend build and test tools and clear the advisories

Story map: chore | Step 2, wave A (runs beside S0.1, S2.2.1 and S3.3.1) | Branch: `chore/frontend-tooling-upgrade` | Worktree: `.scratch/wt/U1`
Token cap: 60k counted | Turn cap: 25 | Estimate: 40k, 18 turns | Helpers: up to 2 cheaper-tier builders + 1 mid-tier reviewer (diff only)
Depends on: nothing. Merge it before the step 2 screen stories, so their PRs only need GitHub's "Update branch".

You are working in the TrueBalance repo. This prompt is self-contained. Do this one story only, as one draft PR. Frontend tooling only.

## Why

`npm audit` on main reports 14 findings in Vite, esbuild, Cypress, `@typescript-eslint` and their dependencies, and PR 55 added 3 in Vitest and tinypool (2 critical). All are dev and build tools, not in the built app [Tested 2026-11-27]. Dependabot PRs 58, 59 and 60 each fix part of this. One upgrade fixes it together.

## Before you start

- This prompt sits in `.scratch/tb-prompts/` inside the repo. `.scratch/` is in `.git/info/exclude`.
- Work only in your worktree, `.scratch/wt/U1`. If it is missing, run from the repo root: `git fetch origin` then `git worktree add .scratch/wt/U1 -b chore/frontend-tooling-upgrade origin/main`. Keep every file you read or write inside the repo.
- Other stories run beside you in their own worktrees. Touch only the files listed under "You own". If you need any other file, stop and ask Veeresh.
- Your first answer, before any edit, states the token cap, the turn cap and your estimate in one line.
- Read the wiki pages named below instead of re-reading the code base. Never read a file twice in this session unless it changed.

## Read first, and nothing else until you need it

`wiki/entities/frontend-shell.md`, `OfflineCPA/frontend/package.json`, `OfflineCPA/frontend/vite.config.ts`, `OfflineCPA/frontend/.eslintrc.cjs`, `.github/workflows/ci.yml`, then the release notes of each package you bump (official sites only).

## You own

`OfflineCPA/frontend/package.json`, `OfflineCPA/frontend/package-lock.json`, `vite.config.ts`, `.eslintrc.cjs` (or its replacement), `tsconfig*.json`, `cypress.config.*`, `src/test-setup.ts`, `.github/workflows/ci.yml` (Node version and frontend job only), and the hash lines of wiki pages citing these files, plus the tooling sentences in `frontend-shell.md`. Never edit anything under `src/features/`, `src/shell/` or `src/shared/` except where a tool upgrade forces a one-line type fix; list any such line in the PR body.

## Change

1. **Bump** Vite, `@vitejs/plugin-react`, Vitest, `@testing-library/*`, jsdom, Cypress and `@typescript-eslint/*` to the lowest versions that clear the advisories, each at least two weeks old. Verify each version and its peer ranges on the package's own release page and tag it.
2. **ESLint.** Keep ESLint 8 if `@typescript-eslint` 8 supports it; move to the flat config only if a bump forces it, and keep every rule, including the two import-boundary overrides, working the same.
3. **Node.** If a bump needs a newer Node, raise it in `ci.yml` and say so.
4. **Audit.** `npm audit --omit=dev` shows 0 findings, and `npm audit` shows 0 critical and 0 high. List anything left with its reason.
5. **Backend packages.** Run `dotnet list OfflineCPA/OfflineCPA.sln package --vulnerable --include-transitive` and paste the result in the PR body. Change no backend package; that is its own story.
6. **Dependabot.** List in the PR body which of PRs 58, 59 and 60 this replaces. Don't close them; Veeresh does.

## Swarm slices (for `pstack:swarm`)

- Slice A: build and test tools (Vite, plugin, Vitest, Testing Library, jsdom, `vite.config.ts`, `test-setup.ts`).
- Slice B: lint and e2e tools (`@typescript-eslint/*`, ESLint config, Cypress and its config).
Both edit `package.json` and the lock file, so the main session applies both slices' version lists in one `npm install` and owns the lock file.

## Tests first (tdd): each failing once, then passing

- The import-boundary lint still fails on a fixture where one feature imports another (show it failing, then remove the fixture).
- Every existing frontend test still passes with the new Vitest.
- `npm run build` output still has no source maps or dev-only code (paste the dist file list).

## Frontend rules

- Your screen is one folder, `OfflineCPA/frontend/src/features/<name>/`, with a `route.tsx` the shell finds by itself (see `wiki/entities/frontend-shell.md`). Never edit `src/shell/`, `src/shared/`, `src/App.tsx` or another feature.
- Call the backend only through `src/shared/api.ts`. Add no npm package: the upgrade story U1 owns `package.json` and the lock file.
- Mockup first: commit `docs/mockups/<name>.html` on its own, in the style of `docs/mockups/app-shell.html`. Veeresh approves it at PR review.
- Plain words on screen, labels on every field, keyboard reachable, errors shown next to the field. Show tax IDs and account numbers only as their last four.

## Budget gate (the turn cap is the one you can count)

- Caps: 60k counted tokens (uncached input plus output) and 25 turns. A turn is one reply from the main session. Estimate: 40k, 18 turns.
- Your coding tool may not show token counts. The turn cap is binding either way, and helper turns count toward it.
- Start every reply with `Turn n of 25`.
- At the end of each pstack step, write one checkpoint line: step, turns used, files read, and the usage your tool shows (or "Data not available.").
- At 80% of either cap, say so in a checkpoint line and cut scope to the gates.
- At either cap, stop. Commit what passes, push, open the draft PR marked "stopped at cap", and report what is left. Never run past a cap to finish.

## Facts (Veeresh's source rules)

- Verify every external fact (IRS line, threshold, standard, library behavior, version) against a primary source before you write it. Copies of one origin count as one source.
- Tag each one inline with a link and agreeing sources over sources checked, for example `[High 3/3]`, `[Moderate 1/1]` or `[Low 1/2]`. If you can't verify it, write "Data not available." and do not guess.
- Label your own tests [Tested] and your design choices [Inferred]. Not legal or tax advice: frame IRS items as recordkeeping for a CPA.

## Wiki rules while stories run in parallel

- Do not edit `wiki/log.md` or `wiki/index.md` (S0.1 is the one exception). Put the log line you would add in the PR body under "Wiki log line".
- On a shared page, change only the `checked:` hash lines and `#L` anchors for files you changed, plus the sentences about your change. Don't reflow, reorder or reword other lines.
- If `.agent/scripts/wiki_lint.py --refresh` exists on main (S0.1 adds it), use it to rewrite stale hashes instead of editing them by hand.
- If GitHub later reports a conflict only in `checked:` lines, take main's side, run `--refresh`, and commit the result. Never rebase or force push.

## How to run this (Veeresh, 2026-11-28)

- Run this prompt through the Cursor `orchestrate` plugin's Orchestrator with these pstack steps, in this order:
  1. `pstack:sharpen`: restate the story, the owned files, the slices and the gates in seven lines or fewer. Agree the interfaces between slices here.
  2. `pstack:ralph`: iterate until the gates pass, at most 3 iterations.
  3. `pstack:swarm`: one builder helper per slice below, at most 2, on the cheaper tier. Give each one only its slice's file list, the agreed interfaces and the tests it must make pass, never the wiki or the whole repo, and an 8-turn cap. The main session integrates and runs the gates.
  4. `pstack:correct`: fix what the gates or the reviewer found, then rerun only the narrow regression.
  5. `pstack:architect`: check the diff against SOLID, the layer rules, the import boundaries and "You own".
- Then tdd (failing test first) and unslop (PR body, docs, comments). If the plugin or a step isn't installed, do that step inline and say so in the report.
- The reviewer (mid-tier, diff only) runs once, after `pstack:correct`. It reads the diff and the files it touches.
- Engineering rules: SOLID, loose coupling, reuse before adding. Domain has no I/O. Application depends on interfaces only. Money is `decimal`. No network calls, CDNs, telemetry or AI SDKs. Fake data only in tests and fixtures. Docs describe only what the code does. Never name a vendor or model in code, docs or commits.

## Gates (paste every output)

- Each new test failing once, then passing.
- `npm ci`, `npm run lint`, `npm test` and `npm run build` in `OfflineCPA/frontend`: paste the counts.
- `python3 .agent/scripts/wiki_lint.py`, run from the worktree root, passes with no STALE entries.
- `git diff --name-only origin/main...HEAD` lists only files under "You own" (paste it).
- `git log origin/main..HEAD --format=%B | grep -i -E "co-authored-by|generated with"` prints nothing.
- CI is green on the draft PR.

## Report back (pstack:teach + i-have-adhd)

Line 1 is the PR link, head SHA and CI result (or "blocked" and why). Then one bullet per Change item, tests run with exact counts, and the one decision you need from Veeresh, if any. Explain any new concept in one plain sentence. End with the footer `Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`, writing "Data not available." for anything you can't measure.

## Git

- Your branch is `chore/frontend-tooling-upgrade`. Conventional Commits, for example `chore(frontend): upgrade build, test and lint tools to clear the advisories`. No `Co-Authored-By` or AI trailer. No "Generated with" line.
- No rebase, no force push, no `git merge`. Open one draft PR and never merge. PR body: "Before:" and "After:" paragraphs, one sentence on what it does, a short "How", the test counts, then "Wiki log line".
