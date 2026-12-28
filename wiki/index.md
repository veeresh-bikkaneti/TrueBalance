# Wiki Index

Catalog of all wiki pages. Updated on every ingest and analysis.

## Overview
- [[overview]] — Module map for the code that is on main.

## Sources
<!-- Add ingested raw source summaries here -->

## Entities
- [[ledger]] — Ledger types, store, routes, tests, and what to change with them.
- [[statement-import]] — Queued batches, staged rows, duplicate flags, and posting.
- [[uploads]] — Upload store, PDF parser, folder watcher, and their tests.
- [[pii-masking]] — The 04b masking core: policy, port, detectors, redaction, and the no-leak gate.
- [[charts-of-accounts]] — Seed JSON, seeder, and `/api/books/setup`.
- [[tax-maps]] — Versioned line maps, yearly figures, and the mileage log.
- [[data-and-migrations]] — DbContext, migrations, triggers, and the snapshot test.
- [[backend-host]] — Program wiring, `.env` loading, errors, and compose.
- [[network-gate]] — Ports, the default-deny network gate, and adapter registration.
- [[payroll]] — Payroll periods, gross to net, withholding lines, and the mockup that waits for a yes.
- [[frontend-shell]] — The screen that exists, and the ADR 0003 layout that is planned.
- [[roadmap-site]] — The published roadmap as a road: shell, scene, live board data, and the 2D fallback.
- [[mobile-app]] — The Android spike: shell, in-process bridge, and its desktop tests.

## Concepts
- [[double-entry-invariants]] — Signed amounts, balance, post, reverse, and period lock.
- [[layout-breakpoints]] — The 768px and 860px cuts, and the check that loads every screen at five widths.
- [[event-log]] — In-memory events, the dispatcher, and the append-only audit table.
- [[pii-boundary]] — What is masked today, and what 06 still has to do.

## Analyses
<!-- Add saved query syntheses and comparisons here -->
