# AGENTS.md: TrueBalance

Read this file, `docs/README.md`, and `docs/specs/prompts/INDEX.md` first. Everything needed to build TrueBalance is in this repo.

## 1. Mission & Non-Negotiable Constraints
- **What TrueBalance is**: Free, open-source, offline bookkeeping app for small businesses and households (`OfflineCPA/`). Keeps balanced books, protects PII by design, installs with one command, and exports CPA-ready tax reports (recordkeeping support only, not tax or legal advice).
- **Offline & PII-by-Design**: Zero new outbound network paths outside `INetworkGate`. Zero raw PII in logs, errors, exports, committed fixtures, or prompts sent to any AI model.
- **Contributor warning**: Do not run real statements, tax forms, or receipts through any build before prompt `06` merges (see `docs/privacy/masking-coverage.md`); use the synthetic fixtures in `OfflineCPA/tests/TrueBalance.Tests/Pii/Fixtures/` only.
- **Placeholders**: Never pre-fill real vendor or business names in templates or sample data; use generic placeholders.

## 2. Repo State & Active Queue
- **Board**: `docs/backlog/backlog.md` is the live board for features, bugs, and tech debt.
- **Current state**: read `git log` and the open pull request list. Do not freeze SHAs or PR numbers in this file again.
- **Plan**: `docs/specs/prompts/INDEX.md` and `docs/architecture/consistency-review.md`. November prototype notes live in `docs/archive/prototype/`.

## 3. Token Economy & Orchestration (First Priority)
- **Pick Tier Up Front**: Classify each PR before starting:
  - **S (Small)**: Baseline (`00`), docs, config, single-module fix — **250k** uncached+out, **2M** cached, **25 turns**, **2 cheaper seats (0 re-votes)**, **$0.25 USD**.
  - **M (Medium)**: Standard feature, DB migration, UI screen — **600k** uncached+out, **6M** cached, **50 turns**, **3 cheaper seats (1 re-vote)**, **$0.75 USD**.
  - **L (Large/Critical)**: PII masking (`04b`), encryption (`06`), ledger core, OCR (`14`) — **1.2M** uncached+out, **12M** cached, **80 turns**, **4 cheaper seats (2 re-votes)**, **$2.00 USD**.
- **Separate Cached vs. Fresh**: Track uncached input, cached input, output tokens, turn count, and USD separately. Cap turns to stop context-reread loops.
- **Meter & 80% Stop**: Read the meter after every step and report with each milestone. At 80% of any cap (tokens, turns or USD), stop and ask Veeresh. No agent grants itself extra budget.
- **Main Session Scope**: Keep the main session strictly to **planning, integrating, and verifying** (<20% of PR budget).
- **Council Panel Seating Loop**: The orchestrator is the **mid-tier model**: it plans, integrates, verifies and accepts. Builders, writers, review seats and QA are **cheaper models** (1 shared evidence pack, parallel clean-context seats, scoped re-votes within the tier limit). The advisor is a **frontier model**, used only at plan forks and the final diff review. Name tiers, never a vendor or model, so any AI tool can run this repo.
- The cap and estimate in each prompt win over these tiers. The tiers apply only to work with no prompt.
- Before the first edit or subagent call, state the cap and your estimated token and USD range. Report uncached input, cached input, output tokens, turns and USD with every milestone result.
- End every milestone report with this footer. A number the tool cannot measure is written "Data not available." and never estimated. When a known number has crossed 80%, the footer starts with WARNING: `Budget: uncached <n> | cached <n> | output <n> | turns <n> | helpers started <n> | advisor calls <n> | $<n> of $<cap> (<p>%)`

### Orchestration loop
- The full loop is in `.agent/prompts/orchestrator-v2.md`.
- At most 2 corrections per subtask. Then the circuit breaker: re-scope, take over, or stop. That choice is a plan fork, so the advisor may make it.
- One reused worker per lane. Start a fresh window after about 12 turns, with a written handoff.
- One evidence pack per lane. Wiki before code.
- Worker reports run about 200 words, never over 300.
- Delegate only sizeable independent work. Review seats advise; the orchestrator's acceptance review and verification are never delegated.
- Run narrow tests per loop. Run the full suite and CI once.
- Council only for money, tax, legal or privacy. The tier's seat counts apply only when a council runs. Otherwise the orchestrator's review is the gate.
- Fixed rules first, task last, so the prompt prefix caches.

## Council of experts and roles

**cheaper model** = the fastest low-cost model your tool offers. **mid-tier model** = a stronger general model. **frontier model** = the strongest model your tool offers.

Reuse the personas already written. Do not copy their text into this file. Master orchestrator: `.agent/agents/orchestrator.md`. Product Owner: `.agent/agents/product-owner.md`.

| Role | Tier | What they do |
| --- | --- | --- |
| **Master orchestrator** | mid-tier model | Plans, briefs, integrates, verifies, accepts. Never does the heavy lift itself. |
| **Council of experts** | cheaper models, one persona each, with a written brief | A **Product Owner** who verifies every tax or filing fact against irs.gov (the IRS portal) and owns acceptance criteria. **Domain experts** such as a CPA or bookkeeper, a small-business owner, a household filer, and privacy and security. Each seat states its persona, its sources and its vote. |
| **Reviewer** | the orchestrator's architect seat, mid-tier model | Checks the work against the ADRs and this file, using `/pstack`, `/potato-mode` and `/gstack`, and accepts or rejects each item. |
| **Advisor** | frontier model | Second opinion only at plan forks and the final diff review. Settles a split there. |

Key commands, and when to use them:
- `/pstack`: on every PR, before opening it. Run sharpen, statechart, swarm, architect, arena, how, tdd, unslop, then the report.
- `/gstack`: when scoping a feature, auditing security, or running browser or QA checks (`/office-hours`, `/autoplan`, `/cso`, `/qa`, `/review`).
- `/potato-mode`: Data not available.

## 4. Mandatory Skills & Frameworks
Load and obey these local skills in `.agent/skills/` alongside `pstack` (Cursor plugin), `dyl-stack` and `gstack` (`garrytan/gstack`):
1. **`i-have-adhd`** (`.agent/skills/i-have-adhd/SKILL.md`): Always on until Veeresh says "stop adhd mode" or "normal mode". Lead with next action on Line 1, restate state every turn, number multi-step tasks (cap 5 visible items), give concrete time estimates, make wins visible, matter-of-fact errors, zero preamble/recap/closers.
2. **`ponytail`** (`.agent/skills/ponytail/SKILL.md`): Default `full` level. Smallest complete change that solves the task. No unasked abstractions, wrappers, or boilerplate. Never cut trust-boundary validation, data-loss error handling, security, or tests for non-trivial logic.
3. **`karpathy-guidelines`** (`.agent/skills/karpathy-guidelines/SKILL.md`): Think Before Coding (surface assumptions), Simplicity First, Surgical Changes (touch only what the task requires), Goal-Driven Execution (verifiable checks).
4. **`llm-wiki`** (`.agent/skills/llm-wiki/SKILL.md`): Local Markdown knowledge base (`raw/` + `wiki/`) replacing Graphify.
5. **`pstack` & `gstack`**:
   - Every PR runs `pstack`: `sharpen` -> `statechart` -> `swarm` -> `architect` -> `arena` -> `how` -> `tdd` (narrow regression only, just enough to clear gates) -> `unslop` on all prose -> report back with `pstack:teach` + `i-have-adhd`.
   - Use `gstack` (`/office-hours`, `/autoplan`, `/cso`, `/qa`, `/review`) when scoping features, auditing security, or running browser/QA checks.
6. **`dyl-stack`**: Run `/dyl-mode` for the slice. Its simplify step may cut how something is built, never a gate, safety rule or owner decision. Run `/dyl-review` in normal mode before the report. Use `/dyl-ready-pr` only for conflicts and CI, and skip its mark-ready step. Helpers run only on the cheaper tier. If the plugin is missing, do each step inline.

## 5. Local LLM Wiki (`raw/` + `wiki/`)
Based on [Karpathy's LLM Wiki](https://gist.github.com/karpathy/442a6bf555914893e9891c11519de94f) with strict source citations:
- **Immutable `raw/`**: Never modify, rename, or delete files inside `raw/`.
- `raw/` holds public project sources only (docs, specs, papers, public web pages). Never put user statements, tax forms (W-2, W-9, 1099), receipts or any PII in `raw/` or `wiki/`. Private sources go in `raw/private/`, which git ignores.
- **Strict Citation Rule (Mandatory)**: Every factual claim, number, quote, or code reference in `wiki/` MUST include an inline pointer. Outside sources use `(source: raw/filename.md#section-or-line)` or `(source: raw/doc.pdf, p. 4)`. A fact about this repo uses `(repo: <path>#L<a>-L<b>)`, as the llm-wiki skill describes. Never summarize away exact figures without linking back.
- **Ingest**: Read new `raw/` file -> write summary in `wiki/sources/` with inline citations -> update `wiki/entities/` and `wiki/concepts/` using `[[wikilinks]]` and citations -> update `wiki/index.md` -> append `## [YYYY-MM-DD] ingest | Title` to `wiki/log.md`.
- **Query**: Read `wiki/index.md` first -> read relevant `wiki/` pages -> follow `(source: raw/...)` back into `raw/` for exact numbers/code -> cite both wiki page and raw file. File reusable syntheses in `wiki/analyses/`.
- **Read order**: Read `wiki/index.md`, then the module page, then only the files that page cites. Open other code only when the page does not answer the question, and then fix the page in the same PR.
- **Lint**: Run `python3 .agent/scripts/wiki_lint.py` to check broken `(source: raw/...)` paths, broken `[[wikilinks]]`, and orphan pages, plus repo pointers and stale hashes, plus review for uncited claims and contradictions.

## 6. Git, Architecture & Verification Rules
1. **One Spec, One Draft PR**: Build in `INDEX.md` order on the branch named in the spec. Open as draft. Never merge, approve, or enable auto-merge (Veeresh merges).
2. **Git Hygiene**: Conventional Commits. No `Co-Authored-By` or AI trailers in commits; no "Generated with" lines in PRs. No rebase, no force push, no `git merge`.
3. **Architecture**: Show a working mockup in `docs/mockups/` before UI code. Enforce Clean Architecture, SOLID, loose coupling, React shell to feature components, and ADRs (change only via superseding ADR).
4. **Facts & Evidence**: Check official docs, source code, or repo files first (`docs/research/verified-facts.md`). Follow the owner's source and evidence rules exactly as written in `docs/specs/prompts/02-security-hardening.md` (section Facts). Tags look like `[High 3/3]`, `[Moderate 1/1]`, `[Low 1/2]`; analysis is `[Inferred]`, direct checks are `[Tested]`.
5. **Wiki stays current**: A PR that changes code updates the wiki page for each module it touched, and `wiki_lint.py` passes with no STALE entries.
6. **Parallel runs**: A new prompt never stops, resets or overrides a run another prompt started. It works in its own branch or worktree, and stops only processes it started.

## Rules and what enforces them
When Veeresh corrects you, fix the mistake and add the rule here. A rule with nothing enforcing it that gets broken again is fixed at a higher level in the same change.

| Rule | Enforced by |
|---|---|
| Wiki `#L` anchors follow the code. Never move them by hand. | `wiki_lint.py` fails on stale hashes; `--refresh` moves the anchors. Test: `.agent/scripts/test_wiki_lint.py`. |
| Every route that adds a paper's rows runs the same checks. | One owner, `OfflineCPA/src/Application/Papers/PaperAddChecks.cs`. A new route that skips it: judgment only. |
| A new check must fail on the bug it guards, with real data on screen. | Judgment only. |
| Do not report another agent's work as done from its own notes; run it. | Judgment only. |
| No AI trailers. | `.agent/scripts/check_ai_trailer.py` in CI. |
| No model names in AGENTS.md, agent personas, prompts or rules. | `.agent/scripts/check_no_model_names.py` in CI. Test: `.agent/scripts/test_check_no_model_names.py`. |
| The orchestrator persona lists only agents that have a file. | `.agent/scripts/check_no_model_names.py` in CI. Test: `.agent/scripts/test_check_no_model_names.py`. |

## Board stages

The Tech board works out each ticket's stage from main's backlog row and the pull requests that name its id (`site/roadmap/src/data/boardStages.ts`; plan in `docs/plans/b5-board-stages.md`). Every build follows these steps:

- **Branch exists (In progress):** open a draft PR. Its title, body or branch name names each id it works on.
- **Council passes (PR):** mark the PR ready. Never before council passes; where no council applies, never before the orchestrator's review passes.
- **Black-box QA starts (QA):** add the `qa` label. Remove it when QA ends.
- **Merge (Delivered):** tick the row in `docs/backlog/backlog.md` in the same PR. A merged PR also delivers an id that its title or head branch names, but never an id named only in its body.
- **Naming:** name in the title or head branch only the ids the PR delivers. Body mentions are fine for In progress, PR and QA, and never deliver. Write "part" next to an id the PR leaves unfinished, in the title or branch, for example `FT-123 part 2` or `ft-123-part`. A part mark there stops a merged PR from delivering that id.
- Never merge a PR yourself.

## 7. Owner-Only Decisions
- Merging any PR.
- Library picks in prompts `06` (encryption), `11` (encrypted store, packaging), and `14` (OCR).
- Any screen differing from the approved setup-wizard mockup.
- Exceeding any token, turn, or USD cap.
