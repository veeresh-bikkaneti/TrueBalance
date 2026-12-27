---
description: Pre-merge review. Checks a branch against the offline, crypto and double-entry rules before a person merges it.
---

# /pre-merge-review - Review Before Merge

$ARGUMENTS

---

## Purpose

Read the diff against `main` and answer each line below with pass, fail or "not touched". Report only. Never merge or approve.

---

## Offline and PII

- [ ] No new outbound path outside `INetworkGate`; no new `HttpClient`, web socket or remote asset in the app or screens.
- [ ] No raw PII in logs, errors, exports, fixtures, wiki pages or AI prompts.
- [ ] Imported and typed text passes through `IPiiMasker` before it is stored.
- [ ] A new package is pinned in `packages.lock.json` or `package-lock.json`, and `THIRD-PARTY-LICENSES.txt` is rebuilt.

## Crypto

- [ ] No key, passphrase or recovery code in a log, URL, settings file or connection string.
- [ ] No home-made cipher or key derivation; a change to either has a superseding ADR.
- [ ] A wrong key, a tampered file and a locked vault still fail closed, with a test.
- [ ] Backups made by the previous version still restore.

## Double entry

- [ ] Every entry balances (debits equal credits); an unbalanced one is refused, with a test.
- [ ] Posted entries are corrected by reversal, not edited or deleted.
- [ ] Money is `decimal`, never `float` or `double`.
- [ ] Every route that adds a paper's rows uses `PaperAddChecks`.
- [ ] A migration runs on the SQLite store and keeps existing rows.

## Proof

- [ ] [/verification-run](verification-run.md) passes, and the output is in the report.
- [ ] Each new check failed before the fix, with real data.
- [ ] `docs/trust.md` still says only what a test or a cited source supports.
