# Changelog

All notable changes to TrueBalance are listed here, newest first. The format follows Keep a Changelog. The release workflow reads the section that matches the version in `OfflineCPA/frontend/package.json` and fails when that section is missing.

## [0.1.0] - 2026-12-17

First Windows release. TrueBalance is recordkeeping support only, not tax or legal advice.

### Added

- Double-entry ledger that keeps books balanced, and locks posted entries.
- One Windows app. Its screens are inside `TrueBalance.exe`, so the exe runs on its own.
- Safe open and first-time setup for your books.
- Encrypted books file, locked with a passphrase, with a recovery code for a forgotten passphrase.
- Bank and card statement import, with a review step before anything is posted.
- Paper inbox, trip logs, expense reports and receipts.
- 1099 vendor summary.
- Reports screen: trial balance, profit and loss, balance sheet, general ledger and more, with month, quarter and custom date ranges, a cash or accrual label, a Close the year tab, an audit log, and a button that builds the CPA packet.
- Encrypted backup and restore.

### Security

- Personal details are masked before they reach a log or an error message.
- Tax IDs and account numbers show only the last four digits.
