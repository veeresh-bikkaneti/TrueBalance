# TrueBalance prompt C1-fix: point the compose backend at the database container

Phase: P0 fix | Branch: `chore/sync-and-security-2026-11-25` (PR 30, existing) | Token cap: 20k | Estimate: 12k | Seats: main session on a cheaper model + 1 mid-tier reviewer
Depends on: PR 30 open at `7c91280` or later.

You are working in the TrueBalance repo on PR 30's branch. Veeresh works in a web interface and runs no commands himself; you run every command. One small fix, one commit, push to the same branch. Do not open a new PR. Do not touch PR 26.

## The bug (architect review, 2026-11-25) [Tested by reading the files at 7c91280]
- `OfflineCPA/docker-compose.yml` passes `CONNECTION_STRING` from `.env` to the backend container.
- `OfflineCPA/.env.example` and `OfflineCPA/scripts/init-env.sh` both write `Host=localhost` into that string.
- Inside the backend container, `localhost` is the backend itself, not the `database` service, so `docker compose up` cannot reach Postgres.
- Postgres is not published (correct, per 02), so `dotnet run` on the host cannot reach it either. The walkthrough tells people to do both.

## Step 0 (paste the output)
```
git fetch origin && git switch chore/sync-and-security-2026-11-25 && git pull --ff-only && git status -sb && git log --oneline -1
```
Stop if the tree is dirty or the head is older than `7c91280`.

## Change
1. `docker-compose.yml`, backend service: stop reading `CONNECTION_STRING`. Build the value in compose so it always points at the service: `ConnectionStrings__DefaultConnection=Host=database;Port=5432;Database=OfflineCPADb;Username=bookkeeping;Password=${POSTGRES_PASSWORD:?required}`. Keep `POSTGRES_PASSWORD` required. Add `depends_on` health waiting only if it is one short block (a `pg_isready` healthcheck on `database` and `condition: service_healthy`).
2. Add `OfflineCPA/docker-compose.dev.yml`, an override for developers who run `dotnet run` on the host. It publishes Postgres on loopback only: `"127.0.0.1:5432:5432"`. The default `docker-compose.yml` still publishes no database port.
3. `.env.example` and `scripts/init-env.sh`: keep `CONNECTION_STRING` with `Host=localhost`, and add one comment line saying it is for `dotnet run` on the host with the dev override, and that compose builds its own string.
4. `walkthrough.md`: two short lines. Full stack: `scripts/init-env.sh` then `docker compose up`. Host run: `docker compose -f docker-compose.yml -f docker-compose.dev.yml up database`, then `dotnet run --project src/Backend`.

## Arena (only if needed)
If GitGuardian flags the new `Password=${POSTGRES_PASSWORD:?required}` line on this commit, a cheaper-model seat checks the Npgsql documentation for support of the standard `PGPASSWORD` environment variable. Use it (drop `Password=` from the string, pass `PGPASSWORD` to the backend) only if the docs confirm it, with a link and tag. Otherwise keep option 1 and explain in the PR body that the hit is an environment reference. Never rewrite history.

## Gates (paste every output)
- `docker compose -f OfflineCPA/docker-compose.yml config` with a sample `.env`: the backend's `ConnectionStrings__DefaultConnection` contains `Host=database`; the database service has no `ports`; no `0.0.0.0`.
- `docker compose -f OfflineCPA/docker-compose.yml -f OfflineCPA/docker-compose.dev.yml config`: the database publishes only `127.0.0.1:5432`.
- If Docker can run here: `docker compose up -d database backend`, wait, then `curl -s -o /dev/null -w '%{http_code}' http://127.0.0.1:8080/api/ledger/balances` prints `200`. Then `docker compose down -v`. If Docker cannot run here, write "Data not available." for this gate and say why.
- `dotnet build OfflineCPA/OfflineCPA.sln -c Release` and `dotnet test` still pass; paste counts.
- `git log -1 --format=%B | grep -i -E "co-authored-by|generated with"` prints nothing.

## Git and report
Conventional Commit: `fix(compose): point the backend at the database service`. No `Co-Authored-By` or AI trailer. No rebase, force push or `git merge`. Push to the same branch; PR 30 stays a draft. Add one line to PR 30's body under Security describing the fix. Never merge.

Report (pstack:teach + i-have-adhd): line 1 is the new head SHA and CI result, then 3 bullets (compose fix, dev override, gate results), then the budget footer:
`Budget: uncached <n> | cached <n> | output <n> | turns <n> | $<n> of $<cap> (<p>%)`
Write "Data not available." for any number you cannot measure. Never name a vendor or model.
