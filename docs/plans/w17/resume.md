# W17 resume (ninth run, 2027-01-01, stopped over the 6M cap at about 6.5M)

Branch `feat/w17-windows-100-b`, worktree `.worktrees/w17`, draft PR 239.

Done this run
- CI reds fixed (roadmap test no longer pins row ids; vault wiki hash). Full backend suite on that code: 1464 passed, 0 failed, 3 skipped.
- TD-098: ws 8.23.4, js-yaml 4.3.3, minimatch 11.0.33 in the lock file; npm audit 0, vitest 393/393. PRs 237, 240, 241 are closed. The 4 alerts are on main and close on merge, so the row stays unticked.
- Scanned W-2/W-9: refused when the kind is picked, sealed copy and inbox row removed unless in use. Last four can be typed on the Vendors screen. Worker reports backend 20/20 and vitest 65/65; not rerun by the orchestrator.

Left, in order
1. Check CI on the head. Run the guard test with the in-use guard turned off; it must fail (`A_scanned_file_kept_as_a_receipt_is_not_removed_by_a_tax_form_pick`).
2. Gaps: no vitest for the papers reload after a refusal; no backend test for last four on the edit route.
3. Flows BG-377, BG-379, BG-380 (`flows.md`): one `MoneyEventPosting` and one add-on-first-use account helper (2100, 1100, 2500). Preview must not create the account; never reuse a user's own account that holds the code; test new, pending and already-posted bank rows. Then 378, 376.
4. TD-329 QA, date tests, test:layout, council, black-box QA, CHANGELOG, docs/ rebuild, wiki_lint, advisor. Tick TD-098 once the alerts are gone.

Open for the owner
- A scanned file can't be known to be a W-2 at upload or in the watched folder, so it sits in the inbox sealed until the kind is picked. Is that enough?

Cost note: a resumed worker is very expensive in cached reads. Start a fresh worker per task and read the meter after each return.

Resume: "Read docs/plans/w17/resume.md in .worktrees/w17 and docs/W17b-windows-100-resume-local.md in the main checkout, and continue with a new cap."
