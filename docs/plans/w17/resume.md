# W17 resume (tenth run, 2027-01-01, stopped OVER the 6M cap: about 8.3M, 7.8M of it cached reads)

Branch `feat/w17-windows-100-b`, worktree `.worktrees/w17`, draft PR 239.

Done this run
- CI fixed and green 7/7 on 231311c4 (SetPaperKind exemption in the lock walk).
- W-2/W-9 rerun by the orchestrator: TaxForm + lock walk 15/15, masking + vault 18/18, vitest 59/59. The in-use guard test fails with the whole guard off and with only the receipt link off.
- Mockup: "Added after approval" section for tax ID last four and W-9 date. Not rendered or layout-checked.
- TD-340 (Plan: Later): Home needs-you line for scans with no kind.

Partial, NOT committed, NOT tested, not in the PR (shared posting + BG-377; worker stopped before the frontend). Backend build error lines: 0
```
 M OfflineCPA/frontend/src/shared/EntryChoice.tsx
 M OfflineCPA/src/Application/Ledger/BookLinking.cs
 M OfflineCPA/tests/TrueBalance.Tests/Ledger/LockGuardWalkTests.cs
?? OfflineCPA/frontend/src/features/sales-tax/
?? OfflineCPA/frontend/src/shared/PostingPreview.tsx
?? OfflineCPA/src/Application/GuidedMoney/
?? OfflineCPA/src/Application/Ledger/AccountOnFirstUse.cs
?? OfflineCPA/src/Application/Ledger/MoneyEvent.cs
?? OfflineCPA/src/Application/Ledger/MoneyEventPosting.cs
?? OfflineCPA/src/Backend/Endpoints/GuidedMoneyEndpoints.cs
?? OfflineCPA/tests/TrueBalance.Tests/GuidedMoney/
```

Left, in order
1. Review and finish BG-377 from the files above (brief: pack-flows.md), then BG-379, BG-380, then 378, 376.
2. Gaps: no vitest for the papers reload after a refusal; no backend test for last four on the edit route.
3. TD-329 QA, date tests, test:layout, council, black-box QA, CHANGELOG, docs/ rebuild, wiki_lint, advisor.

Open for the owner
- OK the new mockup section.
- A scanned file can't be known to be a W-2 at upload, so it sits sealed until the kind is picked. Enough?

Cost: one build worker used most of the budget. Give the next one a turn limit and one small slice (backend, then screen); the meter does not update while a background worker runs.

Resume: "Read docs/plans/w17/resume.md in .worktrees/w17 and docs/W17b-windows-100-resume-local.md in the main checkout, and continue with a new cap."
