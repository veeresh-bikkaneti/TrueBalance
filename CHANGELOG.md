# Changelog

All notable changes to TrueBalance are listed here, newest first. The format follows Keep a Changelog. The release workflow takes the version from the pushed tag (`v1.0.0` reads `## [1.0.0]`) and fails when that section is missing or empty.

## [Unreleased]

### Added

- Estimated tax payments: record each one with its date, quarter, amount and confirmation number, post it or link it to an entry already in your books, attach the confirmation, and export the list as CSV. S corporations can name the shareholder. A new entry is refused while an imported bank line already covers the payment, and a reversed payment can't be changed. If a bank line or entry already holds the money, you can use it or say it is a different payment. Long confirmation numbers stay readable; card, Social Security and employer ID numbers are masked (TD-038).
- A Refresh button in the project site footer to re-fetch live board, release, and pull request data on demand while respecting GitHub's rate-limit window (B4).
- Household books: expenses need no business purpose, money in can be recorded on the Expenses screen, Healthcare items ask about insurance, and the vendor and 1099 page is hidden (TD-055, part).
- Edit and Delete on every expense. A posted expense is reversed, never erased, and a bank line matched to it is free to match again (TD-055).
- A Healthcare expense shows the insurance deposit linked to it, with its date and amount (TD-055).
- "Debit or bank" as a way an expense was paid. It matches imported bank lines, so the same payment is not counted twice (TD-055, part).

## [1.2.5] - Unreleased

### Added

- The CPA packet now holds the Schedule C map with Part III and the chart of accounts (TD-099).
- Locking a year lists bank and card accounts that are not reconciled (TD-104).
- Help says that not every seller has to keep inventory (TD-106).

### Changed

- Reopening a month asks for a reason (TD-103).
- The records footer also names the 4 years for employment tax records (TD-105).

### Fixed

- A hotel stay under $75 with no receipt now gets a warning (BG-310).
- A meals account you added can be counted at half, and your own account on a built-in number is handled (TD-108).
- Setting up books again as another kind is refused, so nothing gets renamed or mixed (TD-109).

## [1.2.4] - Unreleased

### Added

- A 2260 Sales Tax Payable account on business books. Split a deposit and sales tax imposed on the buyer stays out of sales (TD-041).
- A 1200 Inventory account on business books. Once it is used, Schedule C Part III lines 35 and 41 come from it; figures you typed earlier are kept but ignored, past years too (TD-042).
- S corporation books have Meals (counted at half) and Travel accounts, and every account has a kind, so the cash-basis unpaid warning now works there.
- Full license texts ship beside the download and in the app folder (TD-091).
- Workflow checklists for pre-merge review, verification, repo audit and lessons learned (TD-066).
- The project Board page has a donut beside the release meter that shows overall status (Done, Ship, Polish, After launch), with 80% and 90% milestones and the release date.

### Changed

- Part III shows the same line 42 as the report, and asks you to save when the boxes differ (TD-093).
- S corporation: employer payroll taxes go to Form 1120-S line 12, marked as our own reading; older books are moved (BG-125).
- Only the last four digits of a vendor tax ID and the W-9 date are kept. Stored full IDs are deleted when the books open; older backups still hold them. A repeat vendor is now a warning, not a refusal (TD-045).
- The bank pickers also list asset and liability accounts that have no kind.
- Restoring an older backup brings its accounts up to date without a restart.
- Warnings when typed inventory differs from the account, when purchases have no year-end count, and when ending inventory is below zero.
- S corporation books have a credit card account, and the vendors list shows who has no W-9 date.
- The exe stays unsigned for now; README and the trust page say how to check its SHA-256 (TD-092). Books are cash basis: no invoices, bills or aging yet (TD-076).

## [1.2.3] - Unreleased

### Changed

- The app now grows with a wide window instead of stopping at 1180 pixels, and headings and spacing scale with it.
- The project Board page now opens with one "of the way to release" meter, what works today and what is still open.

## [1.2.2] - Unreleased

### Added

- Sort and post now tells you when a category is a suggestion, and why: you used it last time for this payee (TD-072).
- An expense of $75 or more with no receipt now says to find it, with the IRS page that asks for one (TD-073).

### Fixed

- A file that didn't come through the Paper inbox now shows its name on Sort and post (BG-267).
- On the check screen, every count matches the lines listed under it (BG-299).
- Saved trip log, receipt and expense templates now show under Templates (BG-163).
- Dates on the screens read one way, like "Jan 5 2026" (BG-147).
- In a very short window the top and bottom bars scroll away instead of covering your buttons, and your business name shows right after setup (BG-147).

## [1.2.1] - Unreleased

### Added

- Keep goods to sell? Type your inventory, labor and materials under Schedule C Part III. TrueBalance adds your posted purchases, works out cost of goods sold and carries it to line 4. Nothing you type there is posted to your books, and the CPA packet shows the line 4 to use (TD-084).
- Tell TrueBalance what an account you added really holds, like a loan or equipment, so your year-end reports stop saying "Not sure what this is". You only see kinds that fit, each with a plain explanation (TD-088).

### Fixed

- The Sort and post badge now counts only batches that still need you, and a finished batch says "posted, nothing left to sort" (BG-302, BG-303).
- The Paper inbox shows the kind you picked instead of an old suggestion (BG-304).

## [1.2.0] - Unreleased

### Added

- TrueBalance now has a real open-source license: Apache 2.0. The fonts and libraries we lean on are listed in NOTICE (TD-077).
- A dated line above a statement's table was skipped? Press "Add by hand" on the check screen and type it in. It goes through the same repeat check as every other line, so it can't sneak into your books twice. Made a slip? Press Remove and type it again, any time before you add the paper (BG-286).

### Fixed

- A receipt that is only lines of text, with no columns, can now be read. Pick which line is the shop, the day and the total (BG-280).
- Some banks print money out as a plus. TrueBalance now spots that even when the first rows have no balance yet, so money in and money out don't swap places (BG-305).
- A statement whose signs are swapped for the account you picked is now refused, with the reason, in the Paper inbox and on the import screen. Before, money in and money out could land in your books the wrong way round. If a bank's saved layout doesn't fit a new file, that is caught too (BG-309).
- The balance check now says "not checked" until you pick an account. It used to say "passed" too early (BG-309).
- A line you typed by mistake can be removed even when the paper says it was added but its rows are gone (BG-306).
- When some skipped lines aren't in the "Add by hand" list, the warning now stays so you can go and look (BG-307).

## [1.1.4] - Unreleased

**Did you throw away an import after picking the card on an expense?** Look at Expenses after you update. In 1.1.3 and earlier that expense stayed "matched" and never reached your books. It now says "Needs paid with", so you can pick how you paid and post it.

### Added

- Pick the header row yourself when TrueBalance guesses the wrong one, or finds none (BG-283).

### Fixed

- Throwing away an import lets go of the expenses that were waiting for its lines (BG-300).
- An expense whose card line is imported but not posted says it is waiting, not that it is in your books (BG-300).
- A file you uploaded but never added no longer blocks the same file under another name. Once one copy is added, the others are marked as duplicates (BG-301).
- Threw an import away by mistake? Open its paper in the Paper inbox and add it again. The screen no longer says its rows were added when they were not (BG-301).
- "Post anyway" now stops to ask. It names the amount and both accounts, and says the purchase will be counted twice (BG-293).

## [1.1.3] - Unreleased

**Do you use card statements and expense reports for the same card?** Update to this one. In 1.1.2 and earlier, a charge could be booked twice: post the statement line first, then post the same charge on Expenses. Worth a look at your books: search the ledger for the same payee and amount within three days, and reverse the extra entry.

### Added

- A System, Light and Dark switch in the header. Your choice is remembered on this computer (BG-273).

### Fixed

- A card charge is booked once, whichever side you post first. Expenses now says when the card line is already in your books (BG-293).
- You can pick the card account before the category, and the pick stays (BG-294).
- Business payees such as "Office shop" stay readable. People are still masked (BG-295).
- Expenses says what a row still needs instead of "Ready to post", and says "Loading" while the list is on its way (BG-296).
- An expense report is no longer suggested as "Receipt 100% sure" (BG-297).
- Fields are easy to see in dark mode on every screen (BG-298).
- Trip-log checks run again when you leave a row out, and mileage shows as its own row under Schedule C line 9 (BG-288, BG-289, BG-291).

## [1.1.2] - Unreleased

**Do you import card statements and record card expenses?** Update to this one. Before it, a card line could be posted a second time if you restarted the app between posting the expense and importing the statement. If you have done that, look for the same charge booked twice.

### Added

- Trips can be changed after saving, and each one is business, commuting or personal (BG-146, TD-046).
- Schedule C line 9 is worked out from your trip log plus parking and tolls, with the Part IV vehicle questions saved per year (TD-083).
- Vendors carry 1099 details: business type, payment kind, attorney, W-9 date. A line 11 check lists contract labor with no vendor linked (TD-044, TD-045, TD-085).
- A "check before your CPA" list on Reports (TD-086).

### Fixed

- A card statement line is recognised as an expense you already posted, even after a restart (BG-292).
- Unlocking no longer risks hanging while the chart of accounts is topped up.
- A person on your vendor list stays masked in ledger exports when you typed their name in a memo or reference. Company names stay readable (BG-290).
- After a restore, the header says your books are locked. It used to keep saying unlocked.
- Fields have an edge you can see, in light and dark (BG-287).
- Trip-log checks no longer say "passed" when nothing was checked, and bad trip miles are stopped before Add (BG-274, BG-247).

### Notes

- A one-word name typed in a memo stays readable. So does a name typed last name first.

## [1.1.1] - 2026-12-24

**If you use v1.1.0, please update.** v1.1.0 has a bug: a CSV with a DR/CR column reads every line as money in, so payments are posted as deposits. Check anything you imported from such a file.

### Fixed

- A CSV with a DR/CR column no longer reads every line as money in (BG-263).
- For headings Date, Memo, Value, Total, the running total is no longer taken as the amount (BG-265).
- A new layout no longer opens with the last layout's name filled in (BG-266).
- The "Balance adds up" check now says "not checked" when there is no running balance to add up, instead of "passed".

### Notes

- A saved template that seemed to lose its date style and amount layout was traced to a local build carrying old screens. The product did not change (BG-264).

## [1.1.0] - 2026-12-24

### Added

- Person names the books already know are masked wherever the masker runs, and masking the same text twice does not nest a token inside a token (TD-067). A name corpus scored precision 100 and recall 100 (15 true hits, 0 false hits, 0 misses, 16 true clears).
- Settings can remove a plain file under processed/ after its sealed copy opens, and can rotate the data key. The old recovery code stops working, because it still held the retired key. Both actions write a ledger audit row (TD-068).
- R8 round 12 fixes: hash query strings no longer break routing (BG-227); leaving a paper out of the books now requires a short reason, writes an audit row, and is reversible only while no year is locked (BG-228); the Sort screen reloads after post and discard so counts stay fresh (BG-229); a Post with no category picked says so instead of failing silently (BG-226); an unsigned Amount column shows a plain warning with all-out / all-in / signs-correct choices (BG-225).
- Per-year purge screen in Settings: pick a locked year, preview what would go and what stays, type the year to confirm (BG-010).
- Posted-at column in the account register, the general-ledger export and the Schedule C drill-down (TD-080).
- Cash-flow report (indirect method) on the Reports screen with a visible tie-out — a mismatch is shown in red, never hidden (TD-082).
- Bank reconciliation screen: pick an account, key the statement's end date and ending balance, tick cleared lines, finish only at difference $0.00 (TD-069).
- The CPA packet carries a twelfth report, reconciliation: every reconciled account with its reconciled-through date, cleared line count, statement ending balance and difference, plus the asset and liability accounts not yet reconciled (BG-238).
- Close the year offers a year selector listing every year the periods know about, defaulting to the tax year, so a prior year can be locked from the screen; the unimported-papers leave-out tickboxes follow the selected year (BG-240).

### Changed

- The website explains the product: Home says what TrueBalance does, shows real pictures of the app with example data, and backs each trust promise with a check. The download button appears only when a release is published on GitHub; until then the site says "Built, not yet published".
- The website has short addresses (`/roadmap/`, `/board/`, `/features/`, `/screens/`), and the old ones redirect.
- On the roadmap every sign is fully visible, the wheel and Page Down scroll the page again, and the road ends at "Ready for small businesses" with no celebration until the goal is reached.
- The roadmap road panel never covers the stage: two columns at ≥1024px (stage ~2/3, panel ~1/3 with its own scroll), stacked below on smaller screens. Tech-view tickets collapse under a "Tickets (n)" disclosure. The finish arch stays hidden until the last two stops. Sign boards sit wider from the road so no two overlap in depth. Product-view wave lines read as user goals, not plan notes.
- The Pages site is one React app on one header and one theme: Home, the Board, the Feature map, the Screens page and the roadmap road. A single shared data module reads the board file on main, the releases endpoint and the pulls endpoint — unauthenticated, no token anywhere, 60 requests per hour per IP, cached in sessionStorage with a 15-minute TTL plus ETag revalidation, falling back to the copies bundled at build time, with an "as of" stamp from whichever source answered. Product view speaks plain words on every page; Tech view is the only place ticket IDs, counts and PR links (each linked, with its merge commit) render. The old board page is a redirect, and the screen demos wear the same header through a small shared CSS file and header include.
- The Board charts its own numbers from the live rows. Product view shows one Delivery bar — done over the rows not marked Later — with the Later count beside it. Tech view stacks done against open per kind and per wave, each bar carrying its done/total and percent as text, with the open bugs split by severity. A response with no requests left closes the gate until GitHub's reset, so a spent budget reads the cached or bundled copy instead of asking again.
- The roadmap page tells one story in the owner's order: Values and Mission, what works today (plain-words features with a benefit line and a screen thumbnail), big milestones — one per release with its real release date and a plain-words summary — what's next as waves worded as goals, the Vision, and the final destination: the tentative date read from `targetDate` and `targetLabel` in the roadmap's mission file, shown as "Tentative: <date>" or "Date to be set" when empty and never invented, beside a forecast from the current pace labelled as a forecast. The destination panel reveals the vision line and the date word by word, the camera pulls back there, and a warm lamp rises when the walker arrives.
- The roadmap page now has Product view and Tech view: Product shows plain words only (no ticket IDs, FT- numbers or row counts); Tech brings back the board meter and the ticket plates.
- The roadmap build bundles the repo's CHANGELOG.md next to the published page, so release dates no longer 404 on the Pages site.
- Wiki pages that point into the code now follow it when lines move (`wiki_lint.py --refresh`).

### Fixed

- The paper card shows the stage words, and Open, each stage, and Leave out are separate buttons (BG-131).
- Close the year writes a real leave-out, with a reason, before Lock can turn on (BG-253).
- A fresh books file does not start with the plaintext SQLite header. The cipher stays the library default (TD-089).
- New schema changes have one EF migration folder. The older SQLite history folder stays, so books that already applied it still open (TD-023, ADR 0012).
- Ledger → Add account saves again: the screen posts the account type camelCase and the backend now reads the type name in any case, instead of refusing every save with "Pick an account type." (BG-235).
- Reconciliation can be undone: the Reconcile screen shows an Undo reconciliation button while the statement period's newest marker is a finish, the undo writes its own audit row and hides the button, and reversing an entry dated in a reconciled period is now refused until the reconciliation is undone (BG-237).
- The Cash flow report no longer crashes the Reports screen: the generic report fetch no longer runs for cash flow (its panel owns its request and answer shape), a wrong-shaped answer is shown as one plain sentence instead of throwing, and the panel guards every field it reads (BG-246).
- The reports note about reconciliation is data-driven: it names the asset and liability accounts that still carry a balance without a finished reconciliation, and says every balance-carrying account is reconciled once they are, instead of promising a feature that has shipped (BG-243).
- The purge preview offers only originals whose file the vault still holds, so after a successful purge it no longer offers the same year again; the waiting-line and kept-receipt protections still list every file that exists (BG-242).
- A staged paper batch whose single Amount column carries no signs now shows the unsigned-amount warning with the all-out / all-in / signs-correct radios at Sort and post, keeps Post off until a direction is picked, and restates the staged rows when one is picked, so an unsigned column can no longer read every row as money in silently (BG-244).
- The paper map screen's Amount layout select now saves the picked layout's code name instead of its label text, and the backend resolves code names and stored labels but refuses an unknown layout with a plain sentence instead of silently reading Signed, so "signs swapped" and "separate debit and credit columns" picks take effect (BG-245).
- A business-card expense with no matching statement line now posts Dr its category and Cr the card payable account picked on the Expenses screen, and a later card statement import of the same line shows as already in the books, refuses a second post, and matches to the expense's entry instead of double-posting (BG-236).
- The setup wizard numbers only the screens it really walks, so every step reads the same count (Step 1 of 2, then Step 2 of 2, matching the approved mockup); Settings, Templates and Choose a folder no longer claim a step, the footer's Continue names the real next screen, and the window is titled with the business name typed during setup, falling back to the business type only when the books have no name.
- The setup wizard no longer has a Templates step: a template is made on the first paper, and Home's first-run card says so in one line.
- The register shows an entry as soon as it is posted, without picking the account again; the reversal panel's "Reason required" clears as soon as a reason is typed, and the two buttons read "Reverse entry" and "Confirm reversal".
- Purging stored originals takes one locked year (the oldest by default), offers only locked years, refuses and lists any original a kept receipt or a still-waiting statement line needs, and answers with the year and the count. The dialog that offers it comes in wave 2.
- A statement with a title, an account line or a statement period above its header now reads its columns: the header is found inside the first records and the lines above it are listed as skipped, so a preamble no longer leaves a paper with nothing to map.
- A PDF statement reads the header line printed on the page, so its columns map like a CSV's; a PDF with no header line names its columns Column 1..N, so a person can still map it by the sample value instead of being refused.
- A statement's trailing totals row is left out and listed under "Lines not read" with its masked text, instead of failing the whole paper; a statement where more than half the lines have no readable date is still refused with the sentence it always gave.
- Debit and credit header words in the plural (Withdrawals, Deposits, Charges, Payments) are guessed and scored like their singular forms, from the one list of header words.
- A statement with debit and credit columns and no amount column can save a template, because the statement kind now treats an amount column and a debit/credit pair as equal ways to carry the money.
- A saved template can be corrected: "Fix columns" on the templates list opens the paper's check screen with that template loaded, and saving keeps the template's fingerprint, so the same layout keeps matching while the paper on screen is re-read. Entries already added never change.
- A paper reopened without a saved template shows the kind that was confirmed for it instead of an empty pick.
- The batch caption words live in the one inbox rule, so Sort and post and the paper list cannot disagree about a thrown-away batch.
- A double-submitted statement Add can no longer strand a paper's rows (BG-219): the marked-added flag and the staged rows now save together, a second Add on a paper whose rows are on file is a no-op that answers the existing batch instead of refusing, and a paper marked added whose rows are nowhere stages them again, so Add always comes back instead of dead-ending.
- One file drop makes one inbox paper (BG-220): a second drop or change call while one upload is in flight is dropped, and a second copy of the same statement bytes always gets the duplicate badge, including a `.qfx` statement stored under its own extension.
- The window title reads "TrueBalance - <business name>" once books are open and "TrueBalance" alone before setup (BG-222); the app bar shows the name it already kept.
- The vendor list shows a person's name as a name token and keeps a business name readable (BG-254).
- A mask call no longer re-enters itself while loading known names, which crashed with a stack overflow.
- Every app screen fits a phone-width window: at 390px the header is under 120px, tap targets are at least 24px and controls do not overlap (BG-256 to BG-262).
- Security: vite 6.4.6 in the app and website build tools, and minimatch 11.0.10 or later in the app build tools.

### Known limits

- The Windows exe is not code-signed, so SmartScreen warns. Check the SHA-256 before running it.
- Scanned PDFs are refused: there is no OCR.
- Still open: BG-239, BG-241, BG-247, BG-248, BG-250, BG-252.

## [1.0.1] - 2026-12-21

### Fixed

- A paper left out on purpose is stored as left out on the paper itself, so Home can reach "Ready for your CPA" and closing the year no longer needs the allow-unimported override for it. Books made before this change open with every paper still waiting.
- Adding a paper whose ready stage is already done is refused with a plain sentence, so the same rows can never be staged twice through the API.
- The paper check screen runs every check Add runs and shows Add's own sentence when it would refuse the paper, so a statement that cannot be added never looks Ready.
- Re-opening the same paper keeps the bank account picked for it and the check screen judges that pick, so Add stays on without picking it again, while opening a different paper still starts with nothing picked.
- Sort and post read a discarded statement batch as thrown away instead of asking for work that was already discarded.
- Setup's "Continue: Lock and privacy" is a real button, so keyboard and screen-reader navigation reach the last setup step.
- The Schedule C left-out list labels Owner Equity 3000 as "Starting balances you entered - not income" instead of "Not sure what this is".

### Changed

- Dependabot no longer opens major version-update pull requests in any of the three ecosystems; security updates still open.

### Known limits

- The Windows exe is still not code-signed.

## [1.0.0] - 2026-12-20

TrueBalance 1.0.0 for Windows. Recordkeeping support only, not tax or legal advice.

### Added

- An expense can be filed under several categories and posts one balanced entry, one debit per category.
- Payroll records: a period, gross to net, and withholding lines that must add up, posted as one balanced entry. The screen waits on `docs/mockups/payroll.html`.
- S corporation books get an accumulated depreciation account and owner contribution and depreciation templates.
- An axe accessibility pass and a theme contrast test run with the frontend tests.
- A Schedule C map on the Reports tab: every 2026 form line in form order with its subtotal, a readiness pill, a to-do that assigns an account to a line, the excluded and unmapped lists, the tie-out, and a CSV of the same rows.
- A draft headline while any account is unmapped: "Draft line 29, before N unmapped account(s) ($X)", with lines 28 and 29 marked not final until every account has a line.
- Schedule C line 3, line 5 and line 6, with their own Other Income account, word-for-word 2026 form labels, a Part V total named as line 48, and preparer notes on lines 4 and 13.
- A payroll warning on Schedule C when payroll is recorded and the officer pay line is not mapped.
- The 6900 Not deductible (fines, penalties, personal) account for sole proprietors, tied to Schedule C's not-on-Schedule-C line.
- A duplicate flag in the paper inbox: an upload whose content matches an earlier paper names that earlier file.
- A Delete control on every mileage trip, with a confirm step under the log.
- A retry in the paper check screen when the account list fails to read, so Add is never left with no way back.

### Changed

- Theme text and the paper preview follow the same 4.5:1 contrast rule in light and dark.
- Escape no longer leaves a screen while a field is being typed in.
- Year pickers and the 1099 summary follow the book's tax year, not the computer clock.
- One list of steps drives the pills and the step line; the folder step names only the files it reads; the paper stage bar and layout picker read as words.
- The offline claim says only what is measured: the app never sends your books anywhere, and the Windows web component may send its own diagnostic data.
- Every export and download is written by the app itself into `Documents\TrueBalance\Exports`, and the screen names the real file and folder.
- The Cash/Accrual toggle is gone; the report itself says when an unpaid payable or receivable makes a cash-basis figure different.
- Reopening a locked period takes the exact phrase `UNLOCK 2026` and reopens that one period.
- The audit log carries the entry date and the period name in words, and a refused post leaves its own audit row.
- A year close makes Home name the year it locked, while a single-month lock names that month.
- The register running balance follows posting order whatever the display sort, with one stable order for rows on the same date.
- Report warnings are the app's own counts and amounts, so a number in a warning is not masked as personal details.

### Fixed

- The paper inbox works again: the app and the screens now agree on how fixed lists are worded, so a paper can be checked and added.
- A prior-year row says which year it posts to before Post, on the paper check screen as well as Sort and the journal form, and Add asks once and names how many rows.
- Every write path refuses in a locked year: journal, papers, mileage, opening balances, payroll, expenses, transfers and vendor payments.
- The bank account list on a new book shows the chart's real accounts, and a newly opened paper starts with no account picked, so a card statement cannot inherit the account picked before it.
- A first launch no longer answers 500 when two screens ask at once, and Sort picks survive a reload.
- A second paper no longer shows the first paper's layout banner, and the paper check screen shows the backend's own row count notice instead of "N of N of N".
- Two statement batches imported the same day read differently, each named after its own paper's file.
- The paper preview masks labelled account numbers again.
- The odometer is optional on a manual trip, and a bad field shows a plain sentence instead of a raw error.
- A consistent card CSV no longer shows a false balance warning while no account is picked.
- An amount with a minus sign or more than two decimals shows a visible error instead of a silent $0.00.
- A journal draft survives leaving the screen and coming back, and a bad date shows a hint on the field instead of posting silently.
- The CPA packet button answers at once, shows a busy state, and names the saved file.
- The lock banner follows the newest lock event, and Home refreshes when you come back to it.
- Mileage totals keep full precision, and a trip outside the book's tax year is refused on the screen and in a trip paper.
- Long text wraps instead of stretching a column off the screen.
- Back to inbox, Escape and Enter on a ready paper all work, and the last setup step offers its Continue button.
- A report warning reads as a whole sentence again, so a staged-row count is no longer masked as an address.
- The Settings network-attempts list no longer counts the app's own loopback sockets as outbound.
- A minus opening balance is named a credit balance in words and asks for one confirmation before Post.
- A staged statement row that is already in the books no longer counts as unposted, so the warning clears when both registers tie out.
- The reopen picker opens on the month its hint names.
- The Schedule C tie-out sentence names every adjustment the table shows, including the items that come out as not on Schedule C.

### Known limits

- The Windows exe is not code-signed yet.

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
