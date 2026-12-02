# TrueBalance

TrueBalance is a free, open-source bookkeeping app for small businesses and households, with a privacy-first design: balanced double-entry books, PII masking and encryption, offline by default, and a yearly packet a CPA can use to prepare tax returns. TrueBalance is not legal or tax advice.

## Your data, in plain words

The first release is one Windows app. Your books stay on your PC, in one folder (`%LOCALAPPDATA%\TrueBalance`); the books file is encrypted and opens only with your passphrase once it is set; nothing goes to the internet and there is no AI or telemetry. If that is all you need, read the short version for non-technical readers: [docs/trust.md](docs/trust.md). It also explains the Windows warning on first run, how to check your download, and how to remove everything.

**Current state:** the Windows app is being built on `feat/m4-windows-app` (not merged yet). On `main`, the plan is written and agreed and the code is an early prototype. Read the plan before the code:

- [AGENTS.md](AGENTS.md) — working rules, start here
- [docs/README.md](docs/README.md) — index of the whole plan
- [docs/specs/prompts/INDEX.md](docs/specs/prompts/INDEX.md) — the 17 build prompts in order
- [docs/adr/](docs/adr/) — accepted architecture decisions (0001–0011)
- [docs/trust.md](docs/trust.md) — what TrueBalance does with your data, in plain words
- [docs/backlog/product-backlog.md](docs/backlog/product-backlog.md) — ordered backlog with acceptance criteria
- [OfflineCPA/walkthrough.md](OfflineCPA/walkthrough.md) — what the prototype actually does today (and does not)

## Project structure
- `docs/` — research, roadmap, specs, ADRs, backlog, mockups.
- `OfflineCPA/` — the app: .NET 8 backend, React frontend, Windows app, docker-compose.

## Running TrueBalance

### The Windows app (end users)

Download `TrueBalance.exe` from the CI artifact for now: on GitHub, open the run of the "Windows" job on the pull request (Actions tab), scroll to the job summary, and take the `TrueBalance.exe` artifact. The exe is not signed, so Windows shows a SmartScreen warning on first run; check the download against the SHA-256 printed in the job summary before running it. [docs/trust.md](docs/trust.md) walks through both, step by step.

### Docker (developers, unchanged)

The .NET 8 API plus a Vite/React frontend and Postgres, on loopback. Exact commands and known gaps: [OfflineCPA/walkthrough.md](OfflineCPA/walkthrough.md).

### Development

From the `OfflineCPA` folder:

```
dotnet build OfflineCPA.sln -c Release
dotnet test tests/TrueBalance.Tests
```

The frontend builds with `npm ci && npm run build` in `OfflineCPA/frontend`. See [OfflineCPA/walkthrough.md](OfflineCPA/walkthrough.md) for the full development loop.

## Contributing

One spec, one draft PR, built in the order in `docs/specs/prompts/INDEX.md`. See [AGENTS.md](AGENTS.md) for the working rules.
