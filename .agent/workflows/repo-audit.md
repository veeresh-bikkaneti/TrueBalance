---
description: Repo audit. Reads the whole repository for drift between code, docs, wiki and the backlog. Report only.
---

# /repo-audit - Repository Audit

$ARGUMENTS

---

## Purpose

Find what is stale, unproven or risky. Change nothing unless asked.

---

## Behavior

1. Run [/verification-run](verification-run.md) and record what fails.
2. Read `docs/trust.md` and `README.md`. Each claim needs a test or a cited source; open the test and confirm it asserts the claim.
3. Search for new network paths, raw PII in logs or fixtures, and secrets in the tree.
4. Compare `docs/backlog/backlog.md` with `git log` and the open pull requests. A row marked done needs the code.
5. Check that packages match their lock files and `THIRD-PARTY-LICENSES.txt`.
6. Read the wiki pages of the busiest modules against the code.

---

## Output Format

| Finding | Evidence (file:line or command) | Severity | Fix |
|---|---|---|---|

Tag each finding `[Tested]` or `[Inferred]`. List what you did not check.
