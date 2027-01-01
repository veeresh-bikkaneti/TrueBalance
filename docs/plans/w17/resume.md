# W17 resume (thirteenth run, 2027-01-01, stopped at about 4.6M of the 6M cap)

Done this run
- `0202457` had 7/7 CI green.
- Decisions 2a and 2b: MoneyEvent has a category account and a noun; architecture test keeps Domain.Ledger types out of FlowEntryReads.
- Server tax ID errors link to the field.
- BG-379 backend only: `GET/POST /api/guided/card-payouts` and `/preview` (`Application/GuidedMoney/CardPayout*.cs`). Row stays unticked.
- votes.md now carries decision 2c.

Left, in order
1. BG-379 screen (mockup `#card-deposit`). Also add an S-corp 6200 fee test, and hide or mark already-split rows in the payout list.
2. BG-380 as decision 2c: loan payment splits interest and principal; card payment posts whole to the card; card interest is its own charge (Dr interest, Cr card), refused when the books already hold one for that card and statement date (check the books, not just links; reversed entries do not block). Loan picker lists active liabilities; new loan account takes 2100 or next free to 2199. Add the card label change to the mockup as "changed after approval".
3. BG-378, BG-376, then the older list below (QA, council, CHANGELOG, docs, wiki, advisor review).
Not run: advisor final review, full backend suite (filtered 98 passed), check that the new tax ID test fails on old code, wiki update.

Owner step
- About 800 test-output files under `OfflineCPA/.claude-tmp/` were committed in e35cbde1 (not on main). The delete guard blocks the agent from untracking them.
  The owner runs the untrack command from the run report. Squash merge then keeps them off main.

Left, in order
1. BG-379, BG-380 (backend slice, then screen slice), then BG-378, BG-376. Reuse `MoneyEventPosting`, `AccountOnFirstUse`, `FlowEntryReads`, `PostingPreview`, `guided-flow.css`.
   BG-379: sales line first in `MoneyEvent.Lines`; the poster's refusal texts say "this payment", wrong for a deposit.
2. Gaps: server-side tax ID errors are not linked to the field; no vitest for the papers reload after a refusal.
3. TD-329 QA, TD-181/182 ticks, clock tests, council, black-box QA, CHANGELOG, docs/ rebuild, advisor final review.

Open for the owner
- A scanned file can't be known to be a W-2 at upload, so it sits sealed until the kind is picked. Enough?

Cost: tell workers that hook meter numbers are session-wide, or they stop early. One worker costs about 0.5M to 1M.

Resume: "Read docs/plans/w17/resume.md in .worktrees/w17 and docs/W17b-windows-100-resume-local.md in the main checkout, and continue with a new cap."
