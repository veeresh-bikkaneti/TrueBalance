# TD-038 resume (2026-12-30, stopped at 80% of a 1.5M cap counting cached reads)

## Done
- Screen tests for Change (posted, linked, record only), Delete with confirmation, and Attach confirmation.
- Help lines sourced: see docs/research/verified-facts.md, last section.

## Left, in order (stopped at 16 of 20 turns; 638k of the 1.5M uncached+output cap used)
Council ran on 7497b85 plus the owner help line: CPA, bookkeeper and accessibility all said NO-SHIP. Fix these four Musts, then re-vote all three seats.
1. TaxPaymentUseCases GetAsync totals count a payment whose entry was reversed on the Ledger screen. The delete text says "Totals skip reversed entries". Check the CSV export too.
2. TaxPaymentRules.CompanyAccount refuses bank accounts but not credit cards (API only; ruling 6).
3. Focus drops to body after Save changes, Cancel, Delete, Delete payment and Keep payment (WCAG 2.4.3).
4. "Confirmation attached." has no live region; "Payment saved." and the loading text mount with their text (WCAG 4.1.3).

Later, not yet board rows (TD-330+ / BG-400+): "No quarter" offered for estimates and then refused; closed period blocks record-only saves; stale error after Keep payment; "Post new entry" may double count an imported bank line (check EntryChoice first, and in QA); linked edit text overstates "only changes the tag"; field errors not tied by aria-describedby; shareholder dedupe on masked text (unverified).

Then: /verify, commit; server QA with Backend.dll (set ConnectionStrings__DefaultConnection to a temp database, never the exe), real books hash unchanged; test:layout, 0 overlaps; TD-038 tick, CHANGELOG, Docker docs rebuild, wiki_lint, push.

The owner help line is edited in TaxPaymentsScreen.tsx but NOT committed (needs /verify and layout).

## Mockup differences
No 1099 row; "Add shareholder name" input; Add payment is a button, not details; "The company only" option; company accounts are a filtered account list, not the two named options; household picker is one checkbox; extension option has no "(counts toward no quarter)"; no "never offered 5600" note; no "It is not a business expense" on the shareholder line (nor yet on the owner line); menu in main section.

## Resume
cd .worktrees/w14d && git log HEAD..origin/main
