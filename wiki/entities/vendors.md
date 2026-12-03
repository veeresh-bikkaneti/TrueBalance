---
checked:
  OfflineCPA/src/Domain/Entities/Vendor.cs: 94007e0c84d3ff4f98720144c6c29cec8a25a406
  OfflineCPA/src/Application/Interfaces/ISecretCipher.cs: 556fe287dfe45e9eacdc1b9c5d89359d836cf339
  OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.SecretCipher.cs: 9d66d0f01776a392ebf0134bd3220aca81671d1f
  OfflineCPA/src/Application/Vendors/VendorUseCases.cs: 89cd856f446dd8c43aad63f0ec709acea7b58c14
  OfflineCPA/src/Infrastructure/Vendors/EfVendorStore.cs: 08808d4cf313b11b0c3acd9e64bab0b32155fa99
  OfflineCPA/src/Backend/Endpoints/VendorEndpoints.cs: 3b9c9d0679772f8309917691616c28882e1f0329
  OfflineCPA/src/Infrastructure/Migrations/20261202140407_Vendors.cs: c450984054e681bdd8bc27c348be7cd0d5ac91e8
  OfflineCPA/src/Domain/Entities/VendorPayment.cs: b22ac950aebc0f81d6a3c30ee598f5fc10565a12
  OfflineCPA/src/Application/Vendors/VendorPayments.cs: 74cffc090d307c8a4d43019b6e02c8738f154513
  OfflineCPA/src/Application/Ledger/PostStagedRow.cs: 382eac5e6283f46fe1de33c46c7841f93fe2f776
  OfflineCPA/src/Application/Expenses/Expenses.cs: 89eaf9c47edc09e0552b5e9beb106846210ffe9d
  OfflineCPA/src/Application/Reports/BuildReport.cs: 87503471114a059828497e0127262a9cb7b1d33b
  OfflineCPA/src/Infrastructure/Reporting/CpaPacketExporter.cs: adf516bca41bf827166c84f254e6ead633655b52
  OfflineCPA/tests/TrueBalance.Tests/Vendors/VendorTests.cs: 97f961199144621eb1f7a92d885fb803470a850a
---
# Vendors

A vendor is a contractor who may need a 1099. The row keeps the name, the 1099 flag, the tax ID kind, the last four, a keyed fingerprint, and the sealed tax ID. A vendor may have no tax ID yet (repo: OfflineCPA/src/Domain/Entities/Vendor.cs#L7-L22). The name goes through the masker before it is stored, so a tax ID typed into the name is not kept as text. See [[pii-masking]].

`ISecretCipher` seals and opens a small value with the vault data key. The vendor id is the associated data. AES-256-GCM uses a 12-byte nonce and a 16-byte tag (repo: OfflineCPA/src/Application/Interfaces/ISecretCipher.cs#L1-L9) (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.SecretCipher.cs#L1-L36). A locked vault refuses both directions. Opening the bytes with another vendor's id fails.

`VendorUseCases` lists, adds, edits the name and flag, and replaces the tax ID. A second vendor with the same fingerprint is refused, and the message names the vendor already stored (repo: OfflineCPA/src/Application/Vendors/VendorUseCases.cs#L32-L110). The store is EF Core (repo: OfflineCPA/src/Infrastructure/Vendors/EfVendorStore.cs#L1-L24).

`GET /api/vendors` returns the last four only. `POST /api/vendors` adds a row. `PUT /api/vendors/{id}` edits the name and flag. `PUT /api/vendors/{id}/tax-id` replaces the tax ID. No route returns the full number (repo: OfflineCPA/src/Backend/Endpoints/VendorEndpoints.cs#L19-L31). The table is the `Vendors` migration (repo: OfflineCPA/src/Infrastructure/Migrations/20261202140407_Vendors.cs#L14-L35).

## Payment links and the 1099 summary (Release 2)

Posted entries are immutable, so a payment to a vendor is a link, not an edit: `VendorPayment` (Id, VendorId, LedgerEntryId, PaidBy, LinkedAtUtc) in its own `VendorPayments` table, unique on `LedgerEntryId` — one entry pays one vendor (repo: OfflineCPA/src/Domain/Entities/VendorPayment.cs#L1-L37). `PaidBy` is BankOrCash, Card, or NotKnown; posting from an expense defaults it from `PaidWith` (card kinds => Card, Cash => BankOrCash), otherwise NotKnown, and the person can change it in the link list. Link and unlink each write one `LedgerAuditRecords` row (`VendorPaymentLinked`/`VendorPaymentUnlinked`) holding ids only (repo: OfflineCPA/src/Application/Vendors/VendorPayments.cs#L12-L123).

Routes: `GET /api/vendors/1099?year=` returns, per vendor with a linked payment in the year, the masked name, tax ID kind + last four (or "Missing"), paid and counted, paid by card, a not-known flag, and the status: "Needs a 1099" at or over the year's limit, "Under the limit", "Card only", or "Not marked for 1099" when `Issue1099` is false. The limit comes from the tax-year data file via `ITaxMapCatalog.TryGetForm1099Threshold` (`tax-maps/years/2026.json` has 2000, source https://www.irs.gov/pub/irs-pdf/i1099mec.pdf); a year with no file shows "No 1099 limit in the tax-year data for this year" and no pills. Card payments are shown but not counted — the IRS instructions for 1099-MISC/NEC (Rev. December 2026) say payments made with a credit card or payment card are reported on Form 1099-K by the payment settlement entity under section 6050W and are not subject to reporting on 1099-MISC/NEC [High 1/1, primary source] (source: https://www.irs.gov/pub/irs-pdf/i1099mec.pdf). The 2026 limit of $2,000 matches the same instructions' What's New [High 1/1]. A reversed entry and its reversing entry count zero and show as Reversed; NotKnown payments count and flag the row. `GET /api/vendors/{id}/payment-suggestions?year=` lists posted, unlinked, unreversed entries whose description whole-word matches the vendor name (masked text compares to masked text); `POST /api/vendors/{id}/payments` links a list with their PaidBy; `DELETE /api/vendors/{id}/payments/{entryId}` unlinks (repo: OfflineCPA/src/Backend/Endpoints/VendorEndpoints.cs#L45-L80). Posting a Sort-and-post money-out row or an expense with a vendor creates the link in the same unit of work; a matched expense links the matched entry (repo: OfflineCPA/src/Application/Ledger/PostStagedRow.cs#L48-L52) (repo: OfflineCPA/src/Application/Expenses/Expenses.cs#L125-L175).

The "1099 vendor summary" report (by year, tax IDs as last four only) is in the report list, the CSV/XLSX exports (formula-safe cells), and the CPA packet (repo: OfflineCPA/src/Application/Reports/BuildReport.cs#L287-L314) (repo: OfflineCPA/src/Infrastructure/Reporting/CpaPacketExporter.cs#L25-L25). Recordkeeping support only, not tax advice; the full tax ID is never shown and `EncryptedTaxId` is never opened for display.

The screen is step 6, `#/vendors`. While the books are locked it saves nothing and links to step 2. See [[uploads]] for the passphrase that holds the key. `VendorTests` reads the raw table and the route log and asserts the full number is absent (repo: OfflineCPA/tests/TrueBalance.Tests/Vendors/VendorTests.cs#L35-L117).
