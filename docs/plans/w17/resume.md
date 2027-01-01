# W17 resume (twelfth run, 2027-01-01, stopped under the 6M cap: about 4.8M)

Branch `feat/w17-windows-100-b`, worktree `.worktrees/w17`, draft PR 239.

Done this run
- CI red fixed: flow reads moved to `Application/Ledger/FlowEntryReads` (use it for BG-379/380).
- BG-377: "Choose the date you paid." error added; row ticked (board 303 of 309). Council and black-box QA still to run.
- Vendor fields: one tax ID box, new label, errors linked, paper W-9 line, mockup section approved, PUT last-four test.
- `.claude-tmp/` added to .gitignore.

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
