# TrueBalance slice M1: open TrueBalance safely and set up your books

For: a cloud Claude Code session (claude.ai/code) with a fresh clone of `veeresh-bikkaneti/TrueBalance`. Paste this whole prompt as the first message.
Slice: MVP slice 1 of 4 (stories S5.1.2 + S3.6.3 + S5.2.1, plus one lint-tool bump) | One draft PR | Branch: `feat/m1-open-safely`
Token cap: 180k counted | Turn cap: 60 | Estimate: 130k, 45 turns | Helpers: up to 3 cheaper-tier subagents, 10 turns each; no reviewer seat
Depends on: PR 62 (endpoint modules) and PR 64 (frontend tool upgrade) merged into `main`. Unblocks: M2, M3 and M4.

You are working in the TrueBalance repo. This prompt is self-contained: you can't see Veeresh's computer, his prompt folder or any file outside this repo, and you don't need to. Do this one slice only, as one draft PR.

## The MVP decision (Veeresh, 2026-11-28)

TrueBalance's first release is one Windows app. `TrueBalance.exe` starts the ASP.NET backend on `127.0.0.1` and shows the React screens in its own window (WebView2), not a browser tab. Nothing runs on the internet, there is no AI, and closing the window stops the server. Docker (same server) and a browser-only version come later and reuse the same core and screens, so nothing you build may assume one of them. Personal details never show in full on screen: the UI gets masked text, kinds and last fours only.

## What this slice delivers, end to end

A user opens TrueBalance and sees one calm ledger look with a numbered six-step path. Only TrueBalance's own screens can talk to its local server. Step 1 lets them pick who the books are for and the tax year, and set the books up. That is a full vertical slice: theme, security, API and screen, in one PR.

## Session setup (do this first, in your first two turns)

1. `git fetch origin && git status`. If the session already put you on a branch, use it and say its name in your first reply. Otherwise run `git checkout -b feat/m1-open-safely origin/main`.
2. Check the preconditions. Stop and report if either fails, without changing anything:
   - `OfflineCPA/src/Backend/Endpoints/IEndpointModule.cs` exists on `origin/main` (PR 62 merged).
   - `OfflineCPA/frontend/package.json` has `vite` at major version 6 (PR 64 merged).
3. Tools: `dotnet --version` must be 8.x, `node --version` 20 or later, `python3` present. If .NET 8 is missing, try once: `curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 8.0` and add `~/.dotnet` to `PATH`. If the network blocks it, don't look for another way: say so, run the frontend and Python gates, and let CI run the backend tests.
4. Your first reply, before any edit, states the token cap, the turn cap and your estimate in one line, and the branch name.

## Read first, and nothing else until you need it

The wiki is the map, so read it instead of re-reading the code: `wiki/index.md`, `wiki/entities/frontend-shell.md`, `wiki/entities/backend-host.md`, `wiki/entities/network-gate.md`, `wiki/entities/charts-of-accounts.md`, `wiki/entities/tax-maps.md`. Then only the files you change: `OfflineCPA/src/Backend/Program.cs`, `OfflineCPA/src/Backend/Endpoints/BookEndpoints.cs`, `OfflineCPA/src/Infrastructure/Services/JsonChartOfAccountsSeeder.cs`, `OfflineCPA/frontend/src/shell/**`, `OfflineCPA/frontend/src/shared/api.ts`. Never read a file twice in this session unless it changed.

## You own

- Frontend: `OfflineCPA/frontend/src/shell/**`, `src/shared/api.ts`, new `src/shared/theme.css`, `OfflineCPA/frontend/index.html` (only to load the theme), `OfflineCPA/frontend/package.json` and `package-lock.json` (only the font packages and the lint-tool bump below), new `src/features/setup/**`.
- Backend: `OfflineCPA/src/Backend/Program.cs`, new `OfflineCPA/src/Backend/Security/**`, `OfflineCPA/src/Backend/Endpoints/BookEndpoints.cs`, new `OfflineCPA/src/Application/Charts/**` for the settings read.
- Tests for all of these, new `docs/design/ledger-theme.md`, a new wiki page `wiki/entities/local-server-lock.md`, `wiki/entities/frontend-shell.md`, `wiki/entities/charts-of-accounts.md`, and the hash lines of files you changed.
- Don't touch other features, the vault, the ledger, the masker, the seeder's rules or the database.

## Change

### Part A: the ledger look and the six-step path (story S5.1.2)

1. **Theme tokens.** `src/shared/theme.css` holds the tokens, dark variants and base styles in the design spec at the end of this prompt, copied as written. No hard-coded colors anywhere else in the shell or the setup feature.
2. **Bundled fonts.** Young Serif, Atkinson Hyperlegible Next and Atkinson Hyperlegible Mono must ship inside the app. Prefer the `@fontsource` npm packages for each, imported in the theme so Vite bundles the `woff2` files into `dist`. First check on npm that each package exists and when its version was published; use only a version published at least 14 days ago. If one doesn't exist, keep its system-font fallback from the spec and say so. Check each font's licence on its primary source [tag it]. After `npm run build`, `grep -rE "googleapis|gstatic" OfflineCPA/frontend/dist` must print nothing.
3. **Six-step path.** The shell shows the numbered path from the spec: 1 Set up books, 2 Lock them, 3 Choose a folder, 4 Privacy check, 5 Sort and post, 6 1099 vendors, each with its small line. A feature joins the path by exporting `step` (a number) and `label` from its `route.tsx`; steps with no feature yet show as not available, and features without `step` stay off the path. The current step uses `aria-current="step"`; done steps get the tick. It is keyboard reachable.
4. **Header, footer and motion.** The header and footer match the spec (the three seals; "Network calls: 0" shows a value the feature passes, or hides). The staggered load motion runs only when `prefers-reduced-motion` allows it.
5. **Design doc.** `docs/design/ledger-theme.md` records the spec below in plain words (tokens, fonts, path, sheet, seals, motion rules), so later slices read it from the repo.

### Part B: lock the local server to TrueBalance's own screens (story S3.6.3)

The backend listens on `127.0.0.1`. Any web page in any browser on the same PC can try to call that address directly (cross-site request forgery) or by pointing a domain at `127.0.0.1` (DNS rebinding) [verify both on the OWASP pages before writing them in docs].

6. **Loopback only.** Kestrel binds to `127.0.0.1` on a port picked at start (or the configured one), never `0.0.0.0` or another interface.
7. **Host check.** A request whose `Host` header is not `127.0.0.1:<port>` gets 421 and reaches no endpoint.
8. **Launch token.** At start the server makes a random 256-bit token, kept in memory only, and writes it into the served `index.html` as `<meta name="tb-token" content="...">`. Every `/api/*` request must send it as `X-TrueBalance-Token`; a missing or wrong one gets 401 with one plain message and its value is never logged. `shared/api.ts` reads the meta tag once and sends the header on every call, keeping its exported functions and signatures as they are.
9. **Origin check.** A POST, PUT, PATCH or DELETE whose `Origin` is present and not the server's own gets 403. Register no CORS policy at all.
10. **Headers.** Every response: `Content-Security-Policy: default-src 'self'; connect-src 'self'; img-src 'self' data:; font-src 'self'; style-src 'self'; object-src 'none'; base-uri 'none'; frame-ancestors 'none'` (verify each directive on a primary source, and loosen `style-src` only if the build truly needs it, saying why), `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`. Every `/api/*` response also gets `Cache-Control: no-store`.
11. **Logs.** Request logging never writes bodies, query strings, the token or upload file names.
12. **Development.** In the `Development` environment only, the host and token checks accept the Vite dev server origin from configuration. A test proves the default is off.

### Part C: step 1, set up books (story S5.2.1)

13. **Read the settings.** `GET /api/books/settings` returns the supported kinds with a plain-words label each, the tax years each chart has a tax map for, and the current chart and year, or none. Register its use case in `BookEndpoints.AddServices`.
14. **Year choice.** `POST /api/books/setup` takes an optional tax year; it must be one the chart has a map for, otherwise a 400 in plain words that changes nothing. Without it, behaviour stays as today (latest year).
15. **Screen.** `features/setup` is step 1 (`step: 1`, label "Set up books") and follows the step 1 copy in the spec: the kind cards (whatever kinds the server lists), the tax year, the note, then "Set up books". Once set, it shows the current settings read-only. It says plainly this is not tax advice.

### Part D: clear the lint-tool advisories

16. Bump `@typescript-eslint/eslint-plugin` and `@typescript-eslint/parser` to the newest 8.x version published at least 14 days ago (8.73.0 or later should clear the `minimatch` advisories). Keep the lint rule set as it is; fix any new findings in files you own, and list any you had to silence elsewhere instead of fixing. Change no other package version.

## Swarm slices (for helper subagents)

- Helper 1, Part A: `src/shared/theme.css`, the font packages, `src/shell/**`, `index.html`, their tests, `docs/design/ledger-theme.md`.
- Helper 2, Part B: `Backend/Security/**`, `Program.cs`, `shared/api.ts`, their tests.
- Helper 3, Part C backend: `Application/Charts/**`, `BookEndpoints.cs`, their tests.
- The main session builds the setup screen (Part C item 15) after Helper 1 lands, does Part D, integrates and runs every gate.
- In your planning step, agree and write down: the `step`/`label` exports and shell class names, the header and meta tag names and the middleware order, and the `GET /api/books/settings` JSON body. Give each helper only its file list, those agreed interfaces and the tests it must make pass, never the wiki or the whole repo.

## Tests first: each failing once, then passing

- A feature exporting `step: 3` appears third on the path; one without `step` does not appear; the current step is marked and reachable by keyboard.
- With `prefers-reduced-motion: reduce`, no load animation class is applied.
- The built `dist` holds the fonts and no outside host.
- `Host: evil.example` gets 421; `/api/*` without the token or with a wrong one gets 401, with the right one works.
- A POST with `Origin: https://evil.example` gets 403; no `Access-Control-Allow-Origin` header on any response.
- `index.html` carries the meta tag; `shared/api.ts` sends the header on every call (fake `fetch`).
- Every response has the CSP and `nosniff`; `/api/*` has `no-store`.
- After a fake upload with a fake SSN and account number, the log text has neither, nor the file name or the token.
- `GET /api/books/settings` shows none before setup and the chosen kind and year after; a year with no map gets 400 and changes nothing; setup without a year still picks the latest.
- The setup screen shows the settings read-only once they exist.

## Frontend rules

- A screen is one folder, `src/features/<name>/`, with a `route.tsx` the shell finds by itself. Call the backend only through `src/shared/api.ts`.
- Plain words on screen, labels on every field, keyboard reachable, errors next to the field, `prefers-reduced-motion` honoured. Show tax IDs and account numbers only as their last four.

## How to run this (Veeresh's rules)

- Work in these steps, writing one checkpoint line at the end of each: step, turns used, files read, and the usage your tool shows (or "Data not available."). If pstack skills are installed in this session, use them by these names; if not, do each step inline and say so once.
  1. `pstack:sharpen`: restate the slice, the owned files, the helper split and the gates in ten lines or fewer, and agree the interfaces.
  2. `pstack:swarm`: start the helpers as subagents on the cheaper model tier, at most 3, each with a 10-turn cap.
  3. `pstack:ralph`: integrate and iterate until the gates pass, at most 3 rounds.
  4. `pstack:correct`: fix what the gates found, then rerun only the narrow regression.
  5. `pstack:architect`: check the diff against SOLID, the layer rules, the import boundaries and "You own".
  6. tdd throughout (failing test first), then unslop the PR body, docs and comments.
- No reviewer seat: Veeresh's architect reviews the draft PR. Don't spend turns on a review pass of your own beyond step 5.
- Engineering rules: SOLID, loose coupling, reuse before adding. Domain has no I/O. Application depends on interfaces only. Money is `decimal`. No network calls, CDNs, telemetry or AI SDKs in the app. Fake data only in tests and fixtures. Docs describe only what the code does. Never name a vendor or an AI model in code, docs, commits or the PR.

## Budget gate (the turn cap is the one you can count)

- Caps: 180k counted tokens (uncached input plus output) and 60 turns. A turn is one reply from the main session; helper turns count toward it. Estimate: 130k, 45 turns.
- Start every reply with `Turn n of 60`.
- At 80% of either cap, say so in a checkpoint line and cut scope to the gates, in this order of what to drop first: Part D, then the motion polish in item 4.
- At either cap, stop. Commit what passes, push, open the draft PR marked "stopped at cap", and report what is left. Never run past a cap to finish.

## Facts (Veeresh's source rules)

- Verify every external fact (standard, header directive, library behaviour, package version or date, licence) against a primary source before you write it. Copies of one origin count as one source.
- Tag each inline with a link and agreeing sources over sources checked, for example `[High 3/3]`, `[Moderate 1/1]` or `[Low 1/2]`. If you can't verify it, write "Data not available." and do not guess.
- Label your own tests [Tested] and your design choices [Inferred]. Not legal or tax advice.

## Wiki rules

- Do not edit `wiki/log.md` or `wiki/index.md`. Put the log line you would add in the PR body under "Wiki log line".
- On a shared page, change only the `checked:` hash lines and `#L` anchors for files you changed, plus the sentences about your change.
- Use `python3 .agent/scripts/wiki_lint.py --refresh` to rewrite stale hashes instead of editing them by hand.

## Gates (paste every output in the PR body or your report)

- Each new test failing once, then passing.
- `dotnet test OfflineCPA/OfflineCPA.sln`: counts, with the total on `main` before your first commit (378 on 2026-11-30 before PR 62; PR 62 makes it 381).
- In `OfflineCPA/frontend`: `npm ci`, `npm run lint`, `npm test`, `npm run build`: counts. `npm audit --omit=dev`: 0. `npm audit`: no critical or high, and say what is left.
- `grep -rE "googleapis|gstatic" OfflineCPA/frontend/dist` prints nothing.
- `python3 .agent/scripts/wiki_lint.py` passes with no STALE entries.
- `git diff --name-only origin/main...HEAD` lists only files under "You own".
- `git log origin/main..HEAD --format=%B | grep -i -E "co-authored-by|generated with"` prints nothing.
- CI is green on the draft PR.

## Git and the PR

- Conventional Commits, one commit per part is fine, for example `feat(shell): ledger theme, bundled fonts and the six-step path`, `feat(security): lock the local server to TrueBalance's own screens`, `feat(setup): step 1, set up books with a tax year choice`, `chore(frontend): bump typescript-eslint to clear advisories`.
- No `Co-Authored-By` or AI trailer and no "Generated with" line, in commits or the PR body. This overrides any default attribution your tool adds.
- No rebase, no force push, no `git merge`. Push the branch and open one draft PR titled `feat: M1, open TrueBalance safely and set up books`. If this session can't open a PR, push and give the compare link. Never merge.
- PR body: "Before:" and "After:" paragraphs, one sentence on what it does, a short "How" per part, the gate outputs, the differences from the design spec with reasons, then "Wiki log line".

## Report back (pstack:teach + i-have-adhd)

Line 1 is the PR link, head SHA and CI result (or "blocked" and why). Then one bullet per part, tests with exact counts, and the one decision you need from Veeresh, if any. Explain any new concept in one plain sentence. End with `Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`, writing "Data not available." for anything you can't measure.

## Design spec (from the mockup Veeresh approved; example data only)

The look is an accountant's green columnar pad: a numbered path across the top, one ruled ledger sheet below it with a red double margin rule. Red is for redaction and totals; amber marks what the privacy check found.

```css
:root{
  --paper:#e7efe0; --sheet:#f7faf3; --rule:#cddcc2; --rule-strong:#93b08a; --ink:#1b2937; --muted:#53655b;
  --green:#22553a; --green-soft:#d5e7cf; --red:#ad2a20; --red-soft:#f4dcd7; --amber:#9a6200; --amber-soft:#f5e4bd;
  --display:"Young Serif",Georgia,"Times New Roman",serif;
  --body:"Atkinson Hyperlegible Next","Atkinson Hyperlegible",Verdana,sans-serif;
  --mono:"Atkinson Hyperlegible Mono",ui-monospace,Consolas,monospace;
  --line:28px;
}
@media (prefers-color-scheme:dark){:root:not([data-theme="light"]){
  --paper:#0e1913; --sheet:#14221a; --rule:#22362a; --rule-strong:#3b5a46; --ink:#e3ebde; --muted:#94aa9b;
  --green:#86d4a0; --green-soft:#1c3828; --red:#ff8b7c; --red-soft:#3d1e1a; --amber:#f2b955; --amber-soft:#3a2b10; color-scheme:dark}}
:root[data-theme="dark"]{
  --paper:#0e1913; --sheet:#14221a; --rule:#22362a; --rule-strong:#3b5a46; --ink:#e3ebde; --muted:#94aa9b;
  --green:#86d4a0; --green-soft:#1c3828; --red:#ff8b7c; --red-soft:#3d1e1a; --amber:#f2b955; --amber-soft:#3a2b10; color-scheme:dark}
body{background:var(--paper);color:var(--ink);font-family:var(--body);font-size:15.5px;line-height:1.55;
  background-image:repeating-linear-gradient(0deg,transparent 0 calc(var(--line) - 1px),color-mix(in srgb,var(--rule) 55%,transparent) calc(var(--line) - 1px) var(--line))}
h1,h2,h3{font-family:var(--display);font-weight:400;margin:0;text-wrap:balance}
h1{font-size:1.9rem;line-height:1.1} h2{font-size:1.45rem;line-height:1.2} h3{font-size:1.08rem}
.eyebrow{font-family:var(--mono);font-size:.72rem;letter-spacing:.12em;text-transform:uppercase;color:var(--muted)}
.mono,.num{font-family:var(--mono);font-variant-numeric:tabular-nums}
:focus-visible{outline:2px solid var(--red);outline-offset:2px}
.seal span{font-family:var(--mono);font-size:.74rem;padding:4px 10px;border:1px solid var(--rule-strong);border-radius:3px;background:var(--sheet);color:var(--green)}
.seal span.lock{color:var(--amber);border-color:var(--amber)}
.path{list-style:none;margin:0;padding:0;display:grid;grid-template-columns:repeat(6,minmax(0,1fr));border:1px solid var(--rule-strong);background:var(--sheet);border-radius:4px;overflow:hidden}
@media (max-width:760px){.path{grid-template-columns:repeat(3,minmax(0,1fr))}}
@media (max-width:420px){.path{grid-template-columns:repeat(2,minmax(0,1fr))}}
.path li{border-right:1px solid var(--rule)} .path li:last-child{border-right:0}
.path a{display:grid;gap:2px;padding:10px 12px 12px;text-decoration:none;color:var(--muted);height:100%}
.path .n{font-family:var(--mono);font-size:.78rem} .path b{font-weight:600;font-size:.92rem;color:var(--ink)} .path small{font-size:.74rem}
.path a[aria-current="step"]{background:var(--green);color:var(--sheet)} .path a[aria-current="step"] b{color:var(--sheet)}
.path a.done .n::after{content:" ✓";color:var(--green)}
.sheet{position:relative;background:var(--sheet);border:1px solid var(--rule-strong);border-radius:4px;padding:26px 26px 22px 46px;display:grid;gap:18px;min-width:0;
  background-image:linear-gradient(90deg,transparent 22px,var(--red) 22px,var(--red) 23px,transparent 23px,transparent 26px,var(--red) 26px,var(--red) 27px,transparent 27px)}
@media (prefers-reduced-motion:no-preference){
  .path li{animation:rise .45s cubic-bezier(.2,.7,.2,1) both}
  .path li:nth-child(2){animation-delay:.06s}.path li:nth-child(3){animation-delay:.12s}.path li:nth-child(4){animation-delay:.18s}.path li:nth-child(5){animation-delay:.24s}.path li:nth-child(6){animation-delay:.3s}
  .sheet{animation:rise .5s .32s cubic-bezier(.2,.7,.2,1) both}
  @keyframes rise{from{transform:translateY(6px);opacity:.25}to{transform:none;opacity:1}}
}
```

**Header.** Title "TrueBalance". Line under it: "Bookkeeping that stays on this computer. TrueBalance is a Windows app on your PC. No account, no uploads, no AI, and it works with the internet off." Three seals on the right: "Windows app, this PC", "Internet: not used", "Books: locked" (or "Books: open"; amber `lock` style while locked).

**Path** (number, label, small line): 1 Set up books, "Who they're for" · 2 Lock them, "Your passphrase" · 3 Choose a folder, "Where your papers are" · 4 Privacy check, "Find and mask" · 5 Sort and post, "Pick categories" · 6 1099 vendors, "From your W-9s".

**Footer** on each sheet, small mono text: "Stored: this PC, encrypted" · "Network calls: 0" · an optional third note.

**Step 1, first run.** Eyebrow "Step 1 of 6". Heading "Who are these books for?". Lede: "This picks your starting accounts and the tax form your reports line up with. It's a starting point, not tax advice." Radio cards, one per kind the server lists, for example: "Household" / "Budget and spending. No tax-form map."; "Sole proprietor or single-member LLC" / "Maps to Schedule C."; "S corporation" / "Maps to Form 1120-S.". A "Tax year" select with the hint "Only years with a tax-form map are listed." (the server says which). Bottom bar: note "You can't change this after posting, so pick the one your CPA files." and the primary button "Set up books".

**Step 1, already set up.** Heading "Your books are set up". Lede: "These stay fixed once entries are posted. To start over, make new books." A summary list: Books for, Chart of accounts (name and account count), Tax year, Tax-form map (or "None"). Primary button "Next: lock your books" (it leads to step 2 once that feature exists; until then hide it).
