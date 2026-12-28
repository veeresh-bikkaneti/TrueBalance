---
checked:
  OfflineCPA/src/Application/Support/ErrorJournal.cs: e8f2ae2ca91a833435dce18fc187b1b0dee6b68f
  OfflineCPA/src/Application/Support/SaveSupportFile.cs: 5c898fe63fb0c9889e6f0c68d1151451d0be3bc0
  OfflineCPA/src/Infrastructure/Support/SupportModule.cs: e7cb5daabd4a0dbd0ce4b5ce00c0f1114349c943
  OfflineCPA/src/Backend/Endpoints/SupportEndpoints.cs: 7ecadf8689b5fecf7d3068131509aed2c2c5aef6
  OfflineCPA/src/Backend/Extensions/SecureErrorHandling.cs: 745b1b257b7ce37fda2b0582eebe08a83e20fa31
  OfflineCPA/tests/TrueBalance.Tests/Support/SupportFileRouteTests.cs: 55fac2ef38ad18a163985d118e4ba187a11e62b6
---
# Support file and help articles

`POST /api/support/file` writes a text file under the data folder's `support` folder and returns its path (repo: OfflineCPA/src/Backend/Endpoints/SupportEndpoints.cs#L15-L19) (repo: OfflineCPA/src/Infrastructure/Support/SupportModule.cs#L9-L19). No screen calls it yet: the button waits for an approved mockup.

## Rules

- It is an allowlist: app version, operating system, books schema id and the error journal. A locked or broken store gives "unavailable" for the schema (repo: OfflineCPA/src/Application/Support/SaveSupportFile.cs#L30-L70).
- An error is remembered as time, exception types and one method with its line, never a message or a file path, in memory only and at most ten (repo: OfflineCPA/src/Application/Support/ErrorJournal.cs#L13-L68). The masker runs over each line as a second layer.
- Only unhandled request errors are recorded; a locked vault is skipped (repo: OfflineCPA/src/Backend/Extensions/SecureErrorHandling.cs#L31-L41). Background and window crashes are not in it.

## Tests

`SupportFileRouteTests` seeds a name, a vendor, an amount, an account number and a tax ID into a thrown error and asserts none reach the file (repo: OfflineCPA/tests/TrueBalance.Tests/Support/SupportFileRouteTests.cs#L21-L60).

## Help articles

The nine Markdown articles live in `OfflineCPA/frontend/src/features/help/content/`. No screen shows them yet. Check each app statement against code when a feature changes. See [[backend-host]].
