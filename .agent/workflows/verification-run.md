---
description: Run the CI checks on this machine, with the same commands as .github/workflows/ci.yml.
---

# /verification-run - Local CI

$ARGUMENTS

---

## Purpose

Run what CI runs, from the repository root. `.github/workflows/ci.yml` wins if this page differs from it. Report each step as passed, failed (with output) or not run (with the reason).

---

## Backend

```
dotnet restore OfflineCPA/OfflineCPA.sln --locked-mode -p:Configuration=Release
dotnet build OfflineCPA/OfflineCPA.sln --configuration Release --no-restore
dotnet test OfflineCPA/tests/TrueBalance.Tests --configuration Release --no-build --filter Category=TaxMapSchema
dotnet test OfflineCPA/OfflineCPA.sln --configuration Release --no-build
```

## Screens (Node 20)

```
cd OfflineCPA/frontend
CYPRESS_INSTALL_BINARY=0 npm ci
npm run lint
npm test
npm run build
```

Small-window layout: copy the "Small-window layout" step of the `frontend` job. It starts a throwaway backend with synthetic books and runs `npm run test:layout`.

## Roadmap site

```
cd site/roadmap
npm ci
npm test
npm run build
```

Then, from the root, `git status` must show no change under `docs/` that you did not commit.

## Repo checks

```
python3 .agent/scripts/test_wiki_lint.py
python3 .agent/scripts/fixtures/refresh/test_refresh.py
python3 .agent/scripts/wiki_lint.py
python3 .agent/scripts/check_release_workflow.py
python3 .agent/scripts/check_trust_claims.py
python3 .agent/scripts/check_ai_trailer.py
```

## Windows only

On Windows, run the `windows` job's steps: build the screens, copy them to `OfflineCPA/src/Desktop/wwwroot`, run the whole suite, publish, and run both self-tests. On Linux the `[WindowsFact]` tests show as skipped; say so in the report.
