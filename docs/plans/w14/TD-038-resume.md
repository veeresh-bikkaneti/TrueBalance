# TD-038 resume (2026-12-30, stopped at 80% of a 1.5M cap counting cached reads)

## Done
- Screen tests for Change (posted, linked, record only), Delete with confirmation, and Attach confirmation.
- Help lines sourced: see docs/research/verified-facts.md, last section.

## Left, in order
1. In TaxPaymentsScreen.tsx, set OWNER_HELP to "Your own tax from the business bank: posts to Owner Draws. It is not a business expense." Leave SHAREHOLDER_HELP as is (no source). Run /verify before committing.
2. Council (CPA, bookkeeper, accessibility), fix Must findings only.
3. Server QA with Backend.dll and a temp data folder, never the exe. Hash the real books before and after. Attach has not been tried in a browser.
4. test:layout after the last code change, 0 overlaps.
5. Tick TD-038, CHANGELOG [Unreleased], docs/ rebuild in Docker, wiki_lint, push.

## Mockup differences
No 1099 row; "Add shareholder name" input; Add payment is a button, not details; "The company only" option; company accounts are a filtered account list, not the two named options; household picker is one checkbox; extension option has no "(counts toward no quarter)"; no "never offered 5600" note; no "It is not a business expense" on the shareholder line (nor yet on the owner line); menu in main section.

## Resume
cd .worktrees/w14d && git log HEAD..origin/main
