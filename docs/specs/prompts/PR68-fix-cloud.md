# TrueBalance PR 68 fix: reports ready to sit beside M1

For: a cloud Claude Code session with a fresh clone of `veeresh-bikkaneti/TrueBalance`. Run this **after PR 67 (M1) is merged into main**. It rebuilds PR 68 on a fresh branch from the new main and opens one draft PR that replaces it.
Token cap: 70k counted (uncached input plus output) | Turn cap: 25 | Estimate: 45k, 18 turns | Helpers: up to 2 cheaper-tier subagents, 8 turns each; no reviewer seat
Start every reply with `Turn n of 25`. At 80% of either cap, say so and cut item 5 first. At a cap, stop, push what passes and mark the PR body "stopped at cap".

Veeresh's architect reviewed PR 68 on 2026-12-02. The trial balance, profit and loss, balance sheet, general ledger, tax-line summary, receipts index and the CPA packet zip are good, and 387 backend tests pass on main as it was. Five things must change before it can merge.

## Setup

1. `git fetch origin`. Check that `origin/main` contains PR 67 (`OfflineCPA/src/Application/Charts/GetBookSettings.cs` exists). If not, stop and report without changing anything.
2. PR 68 and PR 67 both rewrote wiki `checked:` hash lines, so PR 68 now conflicts with main in about ten wiki pages and nowhere else. Rebuild it by cherry-picking, not merging: `git checkout -b feat/reports-after-m1 origin/main`, then `git cherry-pick` PR 68's commits in order (`git log --reverse --format=%H origin/main..origin/feat/reports-cpa-packet`). On a wiki conflict, take either side and let `wiki_lint.py --refresh` rewrite the hashes after the last pick. Any conflict outside `wiki/` means stop and report. No rebase, no force push, no `git merge`.
3. If the session put you on a forced branch name, use it and say so.
4. If `dotnet` is missing, try once: `curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 8.0` and add `~/.dotnet` to `PATH`. If that fails, say so and rely on CI.

## Change

1. **Build after M1.** M1 added `ITaxMapCatalog.YearsFor(string chart)`. Add it to `ReportTests.FakeTaxMapCatalog` (and any other test fake that implements the interface). Without it the tests don't compile.
2. **Register in the module, not `Program.cs`.** Since PR 62, each endpoint module registers its own services in `AddServices`. Move `AddScoped<BuildReport>()` into `ReportEndpoints.AddServices`, and move `CpaPacketRequest` out of `Program.cs` next to the endpoints. `git diff origin/main -- OfflineCPA/src/Backend/Program.cs` must print nothing.
3. **Take out the 1099 vendor summary for now.** It groups payments by memo text, and a memo is not a vendor, so its totals and its "reportable" column would mislead a CPA. Remove the report kind, its route name and its file from the packet, and its tests. The 1099 summary comes back with slice M2, which adds real vendors with encrypted tax IDs. Keep `Form1099Threshold`; M2 will use it.
4. **Take out the full-TIN switch.** `includeFullTin` turns off masking for every memo and account name in every report, not only tax IDs, and there are no stored tax IDs yet. Remove it from `ReportQuery`, both routes, `ICpaPacketExporter`, `CpaPacketExporter` and the README text. Exports are always masked in this PR. M2 adds a narrow opt-in for vendor tax IDs only.
5. **Tests.** Add or keep: every report and the packet contain no fake SSN or account number from a memo; the packet lists six reports and no 1099 file; `GET /api/reports/1099-summary` gets 400. Show each new test failing once, then passing, where the SDK runs.

Then push the branch and open one draft PR titled `feat(reports): ledger reports and the CPA packet export` with `gh api repos/veeresh-bikkaneti/TrueBalance/pulls -F draft=true` (fields `title`, `head`, `base=main`, `body`). Its body starts with "Replaces #68." Then comment on PR 68 "Replaced by #<new number>." and close it with `gh api -X PATCH repos/veeresh-bikkaneti/TrueBalance/pulls/68 -f state=closed`.

## Gates (paste outputs in the PR body)

- `dotnet test OfflineCPA/OfflineCPA.sln` (395 on main after M1), or CI's count.
- In `OfflineCPA/frontend`: `npm ci`, `npm run lint`, `npm test`, `npm run build`.
- `python3 .agent/scripts/wiki_lint.py --refresh`, then `python3 .agent/scripts/wiki_lint.py` passes. Don't edit `wiki/log.md` or `wiki/index.md`; put the log line in the PR body.
- `git diff --name-only origin/main...HEAD` touches no file under `frontend/src`, `Backend/Security` or `Application/Charts/GetBookSettings.cs`.
- `git log origin/main..HEAD --format=%B | grep -i -E "co-authored-by|generated with"` prints nothing.
- CI green on the new draft PR.

## Rules

- Verify any external fact on a primary source and tag it, for example `[High 3/3]` or `[Moderate 1/1]`; otherwise write "Data not available.". Your own tests are [Tested], design choices [Inferred]. Recordkeeping support only, not tax or legal advice.
- SOLID and the layer rules: Domain has no I/O, Application depends on interfaces only, money is `decimal`. No network calls, CDNs, telemetry or AI SDKs. Fake data only in tests. Never name a vendor or an AI model in code, docs, commits or the PR.
- Conventional Commits, for example `fix(reports): register in the module, drop memo-based 1099 summary and the full-TIN switch`. No `Co-Authored-By` or AI trailer and no "Generated with" or "Generated by" line, in commits or the PR body; this overrides any default your tool adds. Remove the footer from the current PR body too.
- No rebase, no force push, no local `git merge`. Never merge.
- Update the PR body: Before/After, a short How, the gates, what moved to M2, and "Wiki log line".

## Report back

Line 1: the new PR link, head SHA, CI result, and that PR 68 is closed. Then one bullet per item, test counts, and any decision you need. End with `Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`, writing "Data not available." for anything you can't measure.
