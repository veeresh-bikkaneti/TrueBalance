---
checked:
  docs/adr/0010-pii-masking-before-import.md: 99d7139b39965aef01e0ff0e94963e7b5e5db733
  OfflineCPA/src/Domain/Pii/PiiPolicy.cs: aef83732d59c4c544e73937333945aecbe414952
  OfflineCPA/src/Application/Reports/BuildReport.cs: 3a2591c3b3b6c862b095a465d97259d6a72e8189
  OfflineCPA/src/Infrastructure/Pii/Detectors/BankAccountNumberDetector.cs: cec3320053582ad31fccaa7d64aed9e91fa27fa9
  OfflineCPA/src/Application/Interfaces/IPiiMasker.cs: 7a68e9b5da553f318483918b4b6a4dd04e49a3af
  OfflineCPA/src/Infrastructure/Pii/PiiMasker.cs: 7f8af1324c5c5391be40327c945297caf334a11c
  OfflineCPA/src/Infrastructure/Pii/LocalFingerprintKeyStore.cs: fecfcde2d6b5e8c2c89339ed70b771fa98a90c3c
  OfflineCPA/src/Infrastructure/Pii/PiiModule.cs: 8ac82a4eab261dcf631d09eda17248041329ec87
  OfflineCPA/src/Infrastructure/Pii/Detectors/PersonNameDetector.cs: 2de807d3c02129f1c71f484d38ec5dc0bdb9dca4
  OfflineCPA/src/Infrastructure/Pii/BookKnownPersonNames.cs: bf690fc8808d1e759928adcf153809c0abf2ce1a
  OfflineCPA/tests/TrueBalance.Tests/Pii/PersonNameMaskerTests.cs: 177089cbcfbf4e356b2514cd25f934a09126b3b7
  OfflineCPA/tests/TrueBalance.Tests/Pii/PersonNameMaskingTests.cs: 838b8065c8667e318c87601c654ccb136d660e0c
  OfflineCPA/src/Infrastructure/Pii/Detectors/PiiDetectors.cs: 0676ce6070706403fd2014e02ffd53b904b4ce16
  OfflineCPA/src/Infrastructure/Pii/Detectors/SsnDetector.cs: 8173fe31c27dce7c81a307a66efb9d6b4dfa54b1
  OfflineCPA/src/Infrastructure/Pii/Detectors/EinItinDetector.cs: 010b52872b3fc4f2cc8064cb204f33b6d390bf07
  OfflineCPA/src/Infrastructure/Pii/Detectors/AbaRoutingNumberDetector.cs: 9c7f47fe4ea374f862ae466ca2c7b4a57742c962
  OfflineCPA/src/Infrastructure/Pii/Detectors/DateOfBirthDetector.cs: 9f286594f11e24b0448283cbf7f77586159489fe
  OfflineCPA/src/Infrastructure/Pii/Detectors/StreetAddressDetector.cs: f49bd432fb8e9786082a61ac8480e19ebbd44883
  OfflineCPA/src/Infrastructure/Pii/Detectors/PhoneNumberDetector.cs: 42ff20a98eb4c2abda9baeca9d6cedde5b3fbb02
  OfflineCPA/src/Infrastructure/Pii/Detectors/EmailDetector.cs: 0d40ef03c2d9715aa534baf01fcb72cfe17a55f8
  OfflineCPA/src/Application/Ledger/CreateDraftEntry.cs: 11ea4fe9e99ef9979a7ba929782c120691da370a
  OfflineCPA/src/Application/Ledger/ReverseEntry.cs: d144ea41fb106ee69dcfe1796cd3bbdaa8474643
  OfflineCPA/src/Backend/Extensions/PiiRedactionLoggerProvider.cs: 50ff20605e62fc05011c5f6a16392eeb23aeb600
  OfflineCPA/src/Backend/Hosting/BackendHost.cs: 89668340e2ca3d05bc3fdae62ee3e79f84f15588
  OfflineCPA/src/Backend/Endpoints/UploadEndpoints.cs: 1a0363005fd7d633d8386337df21739131ee4e79
  OfflineCPA/tests/TrueBalance.Tests/Pii/Fixtures/FakePii.cs: 862083bc55b6f480ea7f19694bc08750f2eaacf4
  OfflineCPA/tests/TrueBalance.Tests/Pii/PiiNoLeakTests.cs: 3cb7f82fe297406b2bcdc5db9730e2df14fa31d4
  OfflineCPA/tests/TrueBalance.Tests/Imports/ImportNoLeakTests.cs: 3ed55fdde2496a9f0351c865179411bacbc413a6
  OfflineCPA/src/Backend/Endpoints/ReportEndpoints.cs: 0cbd6386d062bca5dca8e1a8098f22a0d0d4f254
  OfflineCPA/tests/TrueBalance.Tests/Pii/PiiGapTests.cs: bb198d1d6ecd492cabb0969d351eaa556c4e3329
  OfflineCPA/tests/TrueBalance.Tests/Reports/ReportWarningTextRouteTests.cs: e1ac1566e981004ddd893155086f8f204956267e
---
# PII masking core

ADR 0010 (accepted) requires masking before any database or log write on the import path (repo: docs/adr/0010-pii-masking-before-import.md#L13-L20). This module is that core, shipped by prompt 04b.

## Layers

The domain owns the policy: `PiiPolicy` takes a local HMAC key plus the detectors and replaces each detected value with a token holding the last four digits and a fingerprint prefix (repo: OfflineCPA/src/Domain/Pii/PiiPolicy.cs#L63-L120). Overlapping matches resolve by type priority first, then position: email, routing (check digit), card, SSN, EIN/ITIN, date of birth and address, phone, then bank account (repo: OfflineCPA/src/Domain/Pii/PiiPolicy.cs#L20-L37). The fingerprint is HMAC-SHA256 over the digits only, so separator variants of one number share a digest (repo: OfflineCPA/src/Domain/Pii/PiiPolicy.cs#L183-L183). BG-151 added two rules: a labeled run of 3–19 digits directly after `acct`, `account`, `card`, `checking` or `savings` (with an optional `#`, `no.`, `number` or `ending in`) is claimed as an account number even when short — a last-four suffix like `acct 4412` is masked whole, while a decimal amount, a date shape or a value already inside a mask token (` fp:` follows) is not (repo: OfflineCPA/src/Infrastructure/Pii/Detectors/BankAccountNumberDetector.cs#L46-L77); and a detected value of four digits or fewer keeps no readable digits, because its "last four" would be the whole value, so its token carries only the fingerprint (repo: OfflineCPA/src/Domain/Pii/PiiPolicy.cs#L213-L236).

The port is narrow: callers pass text through `IPiiMasker.Mask`, or `MaskDetailed` when they store structured matching keys (prompt 05), and hold no detection logic (repo: OfflineCPA/src/Application/Interfaces/IPiiMasker.cs#L6-L16). The adapter takes the key from `Pii:FingerprintKey` (base64) when set, otherwise generates 32 bytes once and persists them to `Pii:FingerprintKeyPath` (default `data/pii-fingerprint.key`, anchored to the app content root by a post-configure step and git-ignored via `**/pii-fingerprint.key`), so fingerprints survive restarts (repo: OfflineCPA/src/Infrastructure/Pii/PiiMasker.cs#L15-L50) (repo: OfflineCPA/src/Infrastructure/Pii/LocalFingerprintKeyStore.cs#L14-L89).

The detectors are one class per type and register through the `PiiModule` adapter module, so prompt 06 adds detectors without touching the host (repo: OfflineCPA/src/Infrastructure/Pii/PiiModule.cs#L9-L20). The set is listed once, in `PiiDetectors.All()`, which the app and the test masker both read (repo: OfflineCPA/src/Infrastructure/Pii/Detectors/PiiDetectors.cs#L9-L25): SSN with invalid-range skips (repo: OfflineCPA/src/Infrastructure/Pii/Detectors/SsnDetector.cs#L12-L53), EIN plus ITIN middle-digit ranges (repo: OfflineCPA/src/Infrastructure/Pii/Detectors/EinItinDetector.cs#L13-L56), ABA routing by check digit (repo: OfflineCPA/src/Infrastructure/Pii/Detectors/AbaRoutingNumberDetector.cs#L12-L40), and 8-17 digit bank account runs with phone, date, amount, and tax-id-shape exclusions (repo: OfflineCPA/src/Infrastructure/Pii/Detectors/BankAccountNumberDetector.cs#L17-L254).

Prompt 06 adds card numbers (Luhn-checked), dates of birth (only after a birth label such as `DOB`, `born` or `birth date`), and US street addresses with any unit, plus PO boxes. Dates and addresses keep no readable digits in their token (repo: OfflineCPA/src/Domain/Pii/PiiPolicy.cs#L39-L50). The three PR 45 gaps are closed in the account detector: unbroken runs of 18 or more digits, account groups joined to an SSN by an underscore (the run after its first separator is offered as a second candidate), and runs split by a double space, `--` or ` - ` (repo: OfflineCPA/src/Infrastructure/Pii/Detectors/BankAccountNumberDetector.cs#L44-L111). Space-grouped runs of eight or more digits are masked by default. A run stays readable only when a list label (`Invoice(s)`, `Inv`, `Inv #`, `Check(s)`, `Chk`, `Order(s)`) sits directly before it and every group is 3 to 6 digits; a card layout (4-4-4-4, 4-6-5, 4-6-4) is masked even then (repo: OfflineCPA/src/Infrastructure/Pii/Detectors/BankAccountNumberDetector.cs#L98-L111). Prompt 06c widened the shapes. Dates of birth take a dash, two-digit years and English month names (repo: OfflineCPA/src/Infrastructure/Pii/Detectors/DateOfBirthDetector.cs#L1-L42). Addresses take the USPS suffix list (without `C`, `Un`, `Is`, `Iss` and `Via`), up to five name words that are not common function words (a capital `A` directly before the suffix still counts), rural and contract routes, and a unit after a PO box (repo: OfflineCPA/src/Infrastructure/Pii/Detectors/StreetAddressDetector.cs#L1-L94). US phone numbers (repo: OfflineCPA/src/Infrastructure/Pii/Detectors/PhoneNumberDetector.cs#L1-L43) and email addresses (repo: OfflineCPA/src/Infrastructure/Pii/Detectors/EmailDetector.cs#L1-L26) have their own detectors and tokens with no readable part; an email's fingerprint covers its lowercased text, and a street address's covers its lowercased text with spacing and punctuation collapsed (repo: OfflineCPA/src/Domain/Pii/PiiPolicy.cs#L185-L196). Names are still not detected; docs/privacy/masking-coverage.md lists every gap. The ledger use cases mask memos on entry create and reverse (repo: OfflineCPA/src/Application/Ledger/CreateDraftEntry.cs#L33-L37) (repo: OfflineCPA/src/Application/Ledger/ReverseEntry.cs#L35-L36).

## Logs and errors

Every console log line is masked before the provider writes it; every message on the exception chain is checked, and a chain that changes under masking is rebuilt from type names and masked messages (repo: OfflineCPA/src/Backend/Extensions/PiiRedactionLoggerProvider.cs#L14-L142). `BackendHost` clears the default providers and wraps the console provider (Server mode) or the rolling Desktop file (repo: OfflineCPA/src/Backend/Hosting/BackendHost.cs#L91-L108). Upload errors quote input, so the route masks the message before returning it (repo: OfflineCPA/src/Backend/Endpoints/UploadEndpoints.cs#L47-L48).

## Tests and fixtures

Detectors read an ASCII-digit copy of the text, so other scripts' digits mask and match like 0-9 (repo: OfflineCPA/src/Domain/Pii/PiiPolicy.cs#L63-L120). Dot, underscore and slash groupings are detected. A separated account run over 17 digits that would leave any digit readable is masked as one token (repo: OfflineCPA/src/Domain/Pii/PiiPolicy.cs#L122-L183). SSNs and ITINs may mix hyphen and space. Day-first dates and dot-grouped amounts stay unmasked. A log line is withheld when masking fails. The key store creates the file once, owner-only on Unix, and stops startup on a short or unreadable file instead of replacing it.

Coverage, known false positives and negatives, and the contributor warning are in docs/privacy/masking-coverage.md. Synthetic fixture values live in one shared folder so 06 extends them (repo: OfflineCPA/tests/TrueBalance.Tests/Pii/Fixtures/FakePii.cs#L11-L58). The no-leak gate: fake values pass through the masker and a stub importer path, then the test asserts none of them appear in any database text column, captured logs, or an error body (repo: OfflineCPA/tests/TrueBalance.Tests/Pii/PiiNoLeakTests.cs#L23-L217). `ImportNoLeakTests` repeats the check through the real importers (repo: OfflineCPA/tests/TrueBalance.Tests/Imports/ImportNoLeakTests.cs#L14-L19). Statement import (prompt 05) cannot merge until it passes.

## Change it safely

Do not add a detector with a network call or an AI hook; local patterns only. Do not put a real or realistic SSN, EIN, ITIN, routing, or account number in a fixture, log line, or wiki page. Keep [[pii-boundary]] and docs/privacy/masking-coverage.md in sync with every detector change. A saved vendor name goes through this masker, and the tax ID is sealed instead of stored as text. See [[vendors]].

## Our own words never go through the masker (BG-198)

Mask user data, not app sentences. Report warnings are written by the app with counts and amounts only, so `ReportEndpoints` returns them whole on both the JSON body and the `X-Report-Warnings` header instead of running `masker.Mask` over them (repo: OfflineCPA/src/Backend/Endpoints/ReportEndpoints.cs#L56-L70). The street detector also stopped reading an ordinary "row" as a street suffix: `Row` is not case-blind in the suffix list, so "12 staged statement row(s)" stays readable while "742 Savile Row" is still masked (repo: OfflineCPA/src/Infrastructure/Pii/Detectors/StreetAddressDetector.cs#L24-L30). `PiiGapTests` holds both directions and `ReportWarningTextRouteTests` reads the warning back through the real host (repo: OfflineCPA/tests/TrueBalance.Tests/Pii/PiiGapTests.cs#L92-L127) (repo: OfflineCPA/tests/TrueBalance.Tests/Reports/ReportWarningTextRouteTests.cs#L26-L47).

## Person names (TD-067)

A person name the books already know is masked wherever the masker runs. Label patterns and a capitalized two-to-three-word run apply only inside a name field, so "Operating Checking" stays readable (repo: OfflineCPA/src/Infrastructure/Pii/Detectors/PersonNameDetector.cs#L10-L26). The fingerprint is 16 hex characters, and masking an existing token does not nest another token inside it (repo: OfflineCPA/src/Domain/Pii/PiiPolicy.cs#L17-L17) (repo: OfflineCPA/src/Domain/Pii/PiiPolicy.cs#L324-L324). Known names load once from vendors and expense payees, skip the business name, and skip any value that already contains ` fp:` (repo: OfflineCPA/src/Infrastructure/Pii/BookKnownPersonNames.cs#L11-L11). The masker does not load them from its constructor. A mask call that starts while names are still loading does not load them again, so a SQL log line cannot recurse into that load (repo: OfflineCPA/src/Infrastructure/Pii/PiiMasker.cs#L106-L145). `PiiModule` registers the name source before the masker (repo: OfflineCPA/src/Infrastructure/Pii/PiiModule.cs#L18-L18). A vendor name is stored masked (repo: OfflineCPA/tests/TrueBalance.Tests/Pii/PersonNameMaskingTests.cs#L203-L203). `PersonNameMaskerTests.Name_corpus_reports_precision_and_recall` scores precision 100 and recall 100 on 15 true hits, 0 false hits, 0 misses and 16 true clears (repo: OfflineCPA/tests/TrueBalance.Tests/Pii/PersonNameMaskerTests.cs#L97-L97). Vote: approach A, unanimous.

A person on the vendor list is saved only as a token, so there is no name to look for in a memo. Text on its way out of the books goes through `MaskForDisplay`, which hashes each run of two or three words and compares it with the saved tokens (repo: OfflineCPA/src/Domain/Pii/PiiPolicy.cs#L308-L348). The ledger report and the removed-entries CSV use it (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L298-L304). Import keeps plain `Mask`: matching compares the text import stored (repo: OfflineCPA/src/Application/Interfaces/IPiiMasker.cs#L18-L24). A one-word name stays readable in a memo.

A date-shaped value with a 19xx or 20xx year is not an account number even when no such date exists, so a bad row can name its date (repo: OfflineCPA/src/Infrastructure/Pii/Detectors/BankAccountNumberDetector.cs#L154-L156).

