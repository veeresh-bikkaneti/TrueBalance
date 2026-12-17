# Changelog

All notable changes to TrueBalance are listed here, newest first. The format follows Keep a Changelog. The release workflow reads the section that matches the version in `OfflineCPA/frontend/package.json` and fails when that section is missing.

## [Unreleased]

### Added

- An expense can be filed under several categories and posts one balanced entry, one debit per category.
- Payroll records: a period, gross to net, and withholding lines that must add up, posted as one balanced entry. The screen waits on `docs/mockups/payroll.html`.
- S corporation books get an accumulated depreciation account and owner contribution and depreciation templates.
- An axe accessibility pass and a theme contrast test run with the frontend tests.

### Changed

- Theme text and the paper preview follow the same 4.5:1 contrast rule in light and dark.
- Escape no longer leaves a screen while a field is being typed in.
- Year pickers and the 1099 summary follow the book's tax year, not the computer clock.
- One list of steps drives the pills and the step line; the folder step names only the files it reads; the paper stage bar and layout picker read as words.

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
