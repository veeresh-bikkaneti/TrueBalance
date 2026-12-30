# TD-038 resume (stopped 2026-12-30: token cap passed, about 5.2M of 3M)

## Done
- Plan and architect rulings: `TD-038.md`.
- Server: commit 9672d05 (tables, twin migrations, use cases, routes, CSV export, route and upgrade tests).

## Left, in order
1. Confirm full `dotnet test` passes (builder never saw the totals).
2. Check that a change (RemoveAsync then RecordAsync) is one transaction (Decision 5), and that a linked payment change only changes its tag.
3. Server gaps: PaperId is not validated and uploads do not take it; backup summary does not count the new tables; ReportFileExporter still has its own CSV formula guard next to Application/Csv/CsvCell.cs.
4. Screen at /estimated-tax with screen test (API shapes: read TaxPaymentEndpoints.cs).
5. Full checks, test:layout, draft PR, council, QA, board tick, CHANGELOG, docs/, wiki.

## Owner to confirm
- Ruling 3 (editing a linked amount) and ruling 5 (household bank-entry picker is not in the mockup).

## Resume
Open a fresh window: "Read ..\TrueBalance-notes\docs\W14d-estimated-tax-payments-local.md, then .worktrees\w14d\docs\plans\w14\TD-038-resume.md, and continue with a new cap."
Real books hash before the run: `.scratch/w14d/books-before.txt` in the main checkout (backend never started).
