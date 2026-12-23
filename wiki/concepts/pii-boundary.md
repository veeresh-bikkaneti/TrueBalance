---
checked:
  docs/adr/0005-pii-minimize-mask-encrypt-ai-boundary.md: b071a1a1f40b6d0aa214dd317a314873c9213604
  docs/adr/0010-pii-masking-before-import.md: 99d7139b39965aef01e0ff0e94963e7b5e5db733
  OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs: 3a8f31f236935d5119882d4ba5ca4f55ceb1db18
  OfflineCPA/src/Infrastructure/Pii/Detectors/PersonNameDetector.cs: 2de807d3c02129f1c71f484d38ec5dc0bdb9dca4
  OfflineCPA/src/Backend/Services/LocalFileProcessorService.cs: 9a1d499f1921d0157cc59696e23bcdcb79ddf9ee
  OfflineCPA/src/Backend/Endpoints/UploadEndpoints.cs: 1a0363005fd7d633d8386337df21739131ee4e79
  OfflineCPA/src/Backend/Extensions/SecureErrorHandling.cs: 02bb3ad8a43a7a42152774e19d46832841585acf
  OfflineCPA/tests/TrueBalance.Tests/SecureErrorHandlingTests.cs: ed608ef9ce658ce40b4dc7aecd865e96795ce413
  OfflineCPA/src/Application/Ledger/DomainEventDispatcher.cs: 4f1408224d3710b077716d95447a85ef3876c93f
---
# PII boundary

ADR 0005 (accepted) is the policy: minimize, mask, and encrypt personal data, and never send raw PII to an AI model (repo: docs/adr/0005-pii-minimize-mask-encrypt-ai-boundary.md#L9-L16). ADR 0010 (accepted) puts a masking core, prompt 04b, before statement import (repo: docs/adr/0010-pii-masking-before-import.md#L10-L11).

## What the code does today

The masking core has landed: domain `PiiPolicy` behind the `IPiiMasker` port, the local detectors including person names, non-destructive tokens (last four digits plus an HMAC fingerprint, 16 hex characters), masked console logs, and masked upload error bodies. See [[pii-masking]]. Person names do not keep a last-four (repo: OfflineCPA/src/Infrastructure/Pii/Detectors/PersonNameDetector.cs#L10-L26). A vendor name is stored masked. The business name stays readable.

The vault seals every upload under a generated name (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs#L157-L207); see [[uploads]] for the key and unlock rules. Its files use a random data key that is stored only sealed, by a passphrase-derived key and, once a recovery code is made, by a code-derived key (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs#L94-L117), and the passphrase can change without encrypting the files again (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs#L73-L92) (repo: OfflineCPA/src/Infrastructure/Vault/EncryptedFileVault.cs#L348-L362). The folder watcher logs `{FileId}`, not the file name (repo: OfflineCPA/src/Backend/Services/LocalFileProcessorService.cs#L66-L67). It stores each file in the vault and queues an import batch, so no name or path reaches the database (repo: OfflineCPA/src/Backend/Services/LocalFileProcessorService.cs#L92-L112). The upload route queues the same way (repo: OfflineCPA/src/Backend/Endpoints/UploadEndpoints.cs#L50-L52). Staged rows hold masked descriptions; see [[statement-import]]. Production error handling registers ProblemDetails and `UseExceptionHandler` (repo: OfflineCPA/src/Backend/Extensions/SecureErrorHandling.cs#L5-L14); the test asserts an unhandled exception body has no stack trace (repo: OfflineCPA/tests/TrueBalance.Tests/SecureErrorHandlingTests.cs#L15). Ledger audit summaries are the fixed strings in the dispatcher, not the memo (repo: OfflineCPA/src/Application/Ledger/DomainEventDispatcher.cs#L24-L29). The Excel export is a view over the database, which now holds only masked text and vault ids.

## Left for 06 (planned)

- The field protector, masked-by-default exports and moving memo masking into the use case (prompt 08).
- Card, date-of-birth, and street-address detectors extend the same fixtures and module.
- Vendor TIN capture for 1099s, and the full no-leak suite.

Coverage, false positives and negatives are documented with citations in docs/privacy/masking-coverage.md.

## Change it safely

Do not add a real statement, a real tax id, or a real account number to fixtures. Contributors must not run real statements before 06 merges (repo: docs/adr/0010-pii-masking-before-import.md#L17). Update this page and [[pii-masking]] in the same PR as any detector or route change.
