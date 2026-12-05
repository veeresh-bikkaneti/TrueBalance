# TrueBalance prompt D1b: apply the pending patch and minor bumps in the frontend lockfile

Phase: P0 chore | Branch: `chore/frontend-lockfile-fixes` (new) | Token cap: 25k | Estimate: 15k | Seats: main session on a cheaper model + 1 mid-tier reviewer
Depends on: PR 32 (D1, `.github/dependabot.yml`) merged, or at least open; this PR touches only `OfflineCPA/frontend/package-lock.json` (and `package.json` only if an `overrides` entry is the only way).

You are working in the TrueBalance repo. Veeresh may run commands himself now, but you still run every command in this prompt. One PR only. Change no app code.

## Why (architect review of PR 32, 2026-11-26)
- Dependabot version updates cover only dependencies listed in `package.json`; indirect ones are updated by security updates ("All dependencies explicitly defined in a manifest are kept up to date by version updates." and "All dependencies defined in lock files with vulnerable dependencies are updated by security updates.", https://docs.github.com/en/code-security/dependabot/working-with-dependabot/dependabot-options-reference) [Moderate 1/1 primary].
- So the grouped weekly PR from D1 will not bring back the indirect bumps in the open single PRs. Closing those PRs without applying them would drop the fixes [Inferred].
- Already on main, nothing to do: #1 form-data (lockfile has 4.0.6) and #3 axios (lockfile has 1.21.1) [Tested at 2d582fd].

## Scope
Apply these indirect patch or minor bumps, each to at least the version its Dependabot PR names:

| PR | Package | Target | Security fix named in its own PR text |
| --- | --- | --- | --- |
| #2 | @babel/core | 7.29.7 | No |
| #5 | brace-expansion (1.x copy) | 1.1.21 | Not named |
| #6 | js-yaml | 4.3.2 | Yes |
| #8 | source-map-js | 1.2.2 | Yes |
| #10 | lodash | 4.18.1 | Yes |
| #16 | postcss | 8.5.33 | Not named |
| #17 | tmp | 0.2.7 | No |
| #18 | baseline-browser-mapping | 2.11.39 | Yes |
| #19 | browserslist | 4.29.6 | Not named |
| #20 | nanoid | 3.3.20 | No |
| #24 | flatted | 3.4.4 | No |

Out of scope (each needs a major bump of a package listed in `package.json`, so it gets its own prompt later): #9 and #21 (cypress), #22 (minimatch with @typescript-eslint), #25 (vite and esbuild). Do not touch them.

## Steps
1. Step 0 (paste output): `git fetch origin && git switch -c chore/frontend-lockfile-fixes origin/main && git status -sb`, then in `OfflineCPA/frontend`: `npm ci && npm run build && npm run lint`. Stop if any fails.
2. `npm update <package> ...` for the packages above (indirect packages update within their parents' ranges). Print each version from `package-lock.json` after the update.
3. If a package cannot reach its target inside its parent's range, use one `overrides` entry for it in `package.json`, and say so in the PR body. If even that breaks the build, leave it out and list it as "Left open".
4. Gates (paste output): `npm ci`, `npm run build`, `npm run lint`, `npm audit --omit=dev` and `npm audit` counts; `git diff --stat origin/main` shows only `package-lock.json` (and `package.json` if step 3 was needed); CI green on the PR.

## Git and report
Conventional Commit: `chore(deps): apply pending patch and minor bumps in the frontend lockfile`. No `Co-Authored-By` or AI trailer. No "Generated with" line. No rebase, force push or `git merge`. One draft PR. Never merge.

PR body: "Before:" and "After:" paragraphs, one sentence on what it does, "How", then a table of each package with old and new version and the Dependabot PR it supersedes, then "Safe to close after merge": #1, #2, #3, #5, #6, #8, #10, #16, #17, #18, #19, #20, #24 (minus anything left open). Say that #9, #21, #22 and #25 stay open.

Report (pstack:teach + i-have-adhd): line 1 is the draft PR link, then 3 bullets (packages updated, anything left open, gate results with counts), then the budget footer:
`Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`
Write "Data not available." for any number you cannot measure. Never name a vendor or model.
