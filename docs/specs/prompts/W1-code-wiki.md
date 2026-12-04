# TrueBalance prompt W1: turn the LLM wiki into a code map agents read before the code

Phase: Chore (docs + lint) | Branch: `docs/code-wiki` (new) | Token cap: 110k | Estimate: 70k | Seats: main session on a cheaper model; Seat A lint (cheaper), Seats B to D module pages (cheaper, one module group each); 1 mid-tier reviewer
Depends on: PR 30 merged (main `b6f08a2` or later).

You are working in the TrueBalance repo. Veeresh works in a web interface and runs no commands himself; you run every command. Docs, the wiki lint script, CI config and agent-instruction files only. Change no app code.

## Why (owner's goal, 2026-11-25)
The LLM wiki exists "so the knowledge is built and agents dont burn tokens re-reading the entire code base." Today it does not do that [Tested at b6f08a2]:
- `wiki/` holds 3 pages (`index.md`, `log.md`, `overview.md`), all empty templates.
- `wiki_lint.py` accepts only `(source: raw/...)` citations, so a page cannot point at code.
- Nothing tells an agent to read the wiki before opening code, and nothing makes a PR keep the wiki current.
- CI (`.github/workflows/ci.yml`) does not run `wiki_lint.py`.

## Step 0 (paste the output)
```
git fetch origin && git status -sb && git log --oneline -3 origin/main
python3 .agent/scripts/wiki_lint.py
find OfflineCPA/src OfflineCPA/frontend/src -type f \( -name '*.cs' -o -name '*.tsx' -o -name '*.ts' \) -not -path '*/Migrations/*' | wc -l
```
Stop if the tree is dirty or `wiki_lint.py` fails on main. Read `AGENTS.md`, `.agent/skills/llm-wiki/SKILL.md`, `docs/architecture/modules.md`, `docs/ledger.md` and ADRs 0003, 0010 and 0011 before you plan.

## Design (build exactly this)

### 1. A second citation kind: repo pointers
- `(source: raw/...)` stays as it is, for immutable outside sources.
- Add `(repo: <path>#L<a>-L<b>)` for anything in the repo outside `raw/` and `wiki/` (code, docs, ADRs, config). `#L<a>` alone is allowed. A path with no line anchor is allowed only for a whole small file (under 60 lines).

### 2. Staleness by content hash, not by date or commit
Every page that has a `(repo: ...)` pointer starts with front matter:
```
---
checked:
  OfflineCPA/src/Domain/Entities/JournalEntry.cs: <git blob sha>
  docs/ledger.md: <git blob sha>
---
```
The value is the output of `git hash-object <path>` at the moment the page was checked against that file. This works inside a PR (no base commit needed) and costs zero tokens to check.

### 3. `wiki_lint.py` additions (Seat A, tdd first)
Keep every current check. Add:
- **BROKEN REPO:** a `(repo: path...)` path that does not exist, or a line anchor past the end of the file.
- **UNCHECKED:** a `(repo: ...)` path missing from the page's `checked:` list.
- **STALE:** a `checked:` hash that differs from `git hash-object` of the file now. Print the page and file, so the fix is obvious: re-read the file, correct the page, update the hash.
- **FORBIDDEN:** a `(repo: ...)` pointer into `raw/private/`, `.env` or any gitignored path (`git check-ignore`).
- A `--refresh <page>` flag that rewrites the `checked:` hashes for one page. The PR that uses it must say in its body which pages it refreshed and that each was re-read. The reviewer rejects a refresh with no matching page edit when the cited lines changed meaning.
- Python standard library only. Call `git` through `subprocess` with a fixed argument list (no shell). Keep it deterministic.
- Fixtures under `.agent/scripts/fixtures/`: one each for broken repo path, line past end, unchecked path, stale hash and forbidden path. tdd: show each fixture failing for the right reason, then the real tree passing.

### 4. Seed pages (Seats B to D, one group each)
One page per module under `wiki/entities/`, and the shared ideas under `wiki/concepts/`. Each page is at most about 60 lines and answers, with a `(repo: ...)` pointer on every fact: what it is for, its main types and files, its invariants, its entry points (endpoints, use cases, services), its tests, and "change it safely" (what else must change with it).
- **Seat B (Ledger):** `wiki/entities/ledger.md` (Domain ledger types, use cases, `ILedgerStore`, `EfLedgerStore`, the `/api/ledger/` routes), `wiki/concepts/double-entry-invariants.md`, `wiki/concepts/event-log.md` (events, dispatcher, `LedgerAuditRecords`, insert-only trigger).
- **Seat C (Import and security):** `wiki/entities/uploads.md` (`ISecureUploadStore`, `SecureUploadStore`, `UploadOptions`, `/api/upload`, `LocalFileProcessorService`, `PdfFileParser`), `wiki/concepts/pii-boundary.md` (ADR 0005 and 0010, what is masked today and what is left for 04b, with the "Left for 04b" items).
- **Seat D (Platform):** `wiki/entities/charts-of-accounts.md` (seed JSON, `JsonChartOfAccountsSeeder`, `/api/books/setup`), `wiki/entities/data-and-migrations.md` (`OfflineCPADbContext`, migrations, snapshot test), `wiki/entities/backend-host.md` (`Program.cs` wiring, `.env` loading, error handling, compose files and the dev override), `wiki/entities/frontend-shell.md` (what exists today, and ADR 0003's target layout as planned, not built).
- Then update `wiki/index.md` (one line per page), `wiki/overview.md` (a short module map with `[[wikilinks]]`, every fact cited) and append one `## [YYYY-MM-DD] ingest | Code map` entry to `wiki/log.md`.
- Write only what the code shows. Anything planned is labelled planned and cites the ADR or prompt. No PII, no real names, no secrets, no copied passwords from history.

### 5. Rules for every future agent
- `AGENTS.md` section 5: add a "Read order" rule: read `wiki/index.md`, then the module page, then only the files that page cites; open other code only when the page does not answer the question, and then fix the page in the same PR.
- `AGENTS.md` section 6: add to the definition of done: "A PR that changes code updates the wiki page for each module it touched, and `wiki_lint.py` passes with no STALE entries."
- `.agent/skills/llm-wiki/SKILL.md`: add a "Code pages" section with the `(repo: ...)` format, the `checked:` front matter, and the refresh rule. Keep the `raw/` rules as they are.
- `.github/workflows/ci.yml`: add one job or step that runs `python3 .agent/scripts/wiki_lint.py` (needs a full checkout of the files, no secrets).

## Gates (paste every output)
- Each new fixture fails with its own label; `python3 .agent/scripts/wiki_lint.py` passes on the tree.
- Edit one cited file in a throwaway working copy (do not commit), run the lint, show STALE for the page that cites it, then `git checkout -- <file>`.
- Reviewer seat: picks 10 random `(repo: ...)` pointers across the pages, opens each line range, and votes on whether the sentence is true. Paste the 10 results. Any false sentence is fixed before the PR opens.
- `grep -rn -i -E 'opus|sonnet|haiku|gpt-|gemini' wiki AGENTS.md .agent/skills/llm-wiki` prints nothing.
- CI on the PR shows the new wiki lint step green.

## Git and report
Conventional Commits: `chore(agent): repo pointers and stale checks in wiki lint`, `docs(wiki): seed the code map`, `chore(agent): read order and wiki definition of done`, `ci: run the wiki lint`. No `Co-Authored-By` or AI trailer. No "Generated with" line. No rebase, force push or `git merge`. Open one draft PR. Never merge.

Report (pstack:teach + i-have-adhd): line 1 is the draft PR link. Then 3 to 5 bullets: pages written (count and names), lint checks added, the 10-pointer spot check result, CI result, full head SHA. End with the budget footer:
`Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`
Write "Data not available." for any number you cannot measure. Never name a vendor or model; say cheaper, mid-tier or frontier model.
