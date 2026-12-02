---
checked:
  OfflineCPA/src/Domain/Entities/Vendor.cs: 94007e0c84d3ff4f98720144c6c29cec8a25a406
  OfflineCPA/src/Application/Interfaces/ISecretCipher.cs: 556fe287dfe45e9eacdc1b9c5d89359d836cf339
  OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.SecretCipher.cs: 9d66d0f01776a392ebf0134bd3220aca81671d1f
  OfflineCPA/src/Application/Vendors/VendorUseCases.cs: 89cd856f446dd8c43aad63f0ec709acea7b58c14
  OfflineCPA/src/Infrastructure/Vendors/EfVendorStore.cs: 08808d4cf313b11b0c3acd9e64bab0b32155fa99
  OfflineCPA/src/Backend/Endpoints/VendorEndpoints.cs: 57769712b9ec30b1980a9cf51f1eb72670a41187
  OfflineCPA/src/Infrastructure/Migrations/20261202140407_Vendors.cs: c450984054e681bdd8bc27c348be7cd0d5ac91e8
  OfflineCPA/tests/TrueBalance.Tests/Vendors/VendorTests.cs: 20a5e782dd9c3c5514c9cccda9cd5466acb5d566
---
# Vendors

A vendor is a contractor who may need a 1099. The row keeps the name, the 1099 flag, the tax ID kind, the last four, a keyed fingerprint, and the sealed tax ID. A vendor may have no tax ID yet (repo: OfflineCPA/src/Domain/Entities/Vendor.cs#L7-L22). The name goes through the masker before it is stored, so a tax ID typed into the name is not kept as text. See [[pii-masking]].

`ISecretCipher` seals and opens a small value with the vault data key. The vendor id is the associated data. AES-256-GCM uses a 12-byte nonce and a 16-byte tag (repo: OfflineCPA/src/Application/Interfaces/ISecretCipher.cs#L1-L9) (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.SecretCipher.cs#L1-L36). A locked vault refuses both directions. Opening the bytes with another vendor's id fails.

`VendorUseCases` lists, adds, edits the name and flag, and replaces the tax ID. A second vendor with the same fingerprint is refused, and the message names the vendor already stored (repo: OfflineCPA/src/Application/Vendors/VendorUseCases.cs#L32-L110). The store is EF Core (repo: OfflineCPA/src/Infrastructure/Vendors/EfVendorStore.cs#L1-L24).

`GET /api/vendors` returns the last four only. `POST /api/vendors` adds a row. `PUT /api/vendors/{id}` edits the name and flag. `PUT /api/vendors/{id}/tax-id` replaces the tax ID. No route returns the full number (repo: OfflineCPA/src/Backend/Endpoints/VendorEndpoints.cs#L19-L31). The table is the `Vendors` migration (repo: OfflineCPA/src/Infrastructure/Migrations/20261202140407_Vendors.cs#L14-L35).

The screen is step 6, `#/vendors`. While the books are locked it saves nothing and links to step 2. See [[uploads]] for the passphrase that holds the key. `VendorTests` reads the raw table and the route log and asserts the full number is absent (repo: OfflineCPA/tests/TrueBalance.Tests/Vendors/VendorTests.cs#L35-L117).
