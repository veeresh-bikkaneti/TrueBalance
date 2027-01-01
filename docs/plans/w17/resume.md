# W17 resume (eleventh run, 2027-01-01, stopped under the 6M cap: about 4.5M)

Branch `feat/w17-windows-100-b`, worktree `.worktrees/w17`, draft PR 239.

Done this run
- BG-377 built: shared `MoneyEventPosting` + `AccountOnFirstUse`, backend (`4935f811`), screen (`43dab7cb`), shared `shared/guided-flow.css`. GuidedMoney + lock walk 24/24, vitest 401/401, layout check passed locally (menu check needs playwright, CI runs it).
- BG-377 row NOT ticked: no council review and no black-box QA yet.

BG-377 mockup differences
- "Paid to" is a text field, not a select (no list of states exists).
- No inline "Choose the date you paid." message; Save stays off.
- No "Board row" chip. Entry choice is styled like the estimated-tax screen.

Left, in order
1. BG-379, BG-380 (backend slice, then screen slice), then BG-378, BG-376. Reuse `MoneyEventPosting`, `AccountOnFirstUse`, `PostingPreview`, `guided-flow.css`.
2. Gaps: no vitest for the papers reload after a refusal; no backend test for last four on the edit route.
3. TD-329 QA, TD-181/182 ticks, clock tests (decision 4), council, black-box QA, CHANGELOG, docs/ rebuild, advisor final review.

Open for the owner
- OK the "Added after approval" mockup section.
- A scanned file can't be known to be a W-2 at upload, so it sits sealed until the kind is picked. Enough?

Cost: one flow (backend review, screen worker, checks, CI) is about 2M. A run that builds the four remaining flows needs about 10M.

Resume: "Read docs/plans/w17/resume.md in .worktrees/w17 and docs/W17b-windows-100-resume-local.md in the main checkout, and continue with a new cap."
