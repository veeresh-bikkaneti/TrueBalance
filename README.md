# TrueBalance

TrueBalance is a free, open-source bookkeeping app for small businesses and households, with a privacy-first design: balanced double-entry books, an encrypted books file, personal details masked in the app's own log and error messages, no web calls from the app's own code, and a yearly packet a CPA can use to prepare tax returns. TrueBalance is not legal or tax advice.

## Your data, in plain words

The first release is one Windows app. Your books stay on your PC, in one folder (`%LOCALAPPDATA%\TrueBalance`); the books file is encrypted and opens only with your passphrase once it is set; the app's own code makes no web calls (a test scans the source for web clients and another watches for open sockets) and registers no AI assistant. If that is all you need, read the short version for non-technical readers: [docs/trust.md](docs/trust.md). It also explains the Windows warning on first run, how to check your download, and how to remove everything.

**Scope:** the books are cash basis. There are no invoices, bills or aging reports for now. "Accrual" is only a label on reports and the CPA packet; it changes no number.

**Current state:** the shipping app is the Windows exe described in the walkthrough. The board and the open pull requests say what is in flight. Read the plan before the code:

- [AGENTS.md](AGENTS.md) — working rules, start here
- [docs/README.md](docs/README.md) — index of the whole plan
- [docs/specs/prompts/INDEX.md](docs/specs/prompts/INDEX.md) — the 17 build prompts in order
- [docs/adr/](docs/adr/) — accepted architecture decisions (0001–0011)
- [docs/trust.md](docs/trust.md) — what TrueBalance does with your data, in plain words
- [docs/backlog/product-backlog.md](docs/backlog/product-backlog.md) — ordered backlog with acceptance criteria
- [OfflineCPA/walkthrough.md](OfflineCPA/walkthrough.md) — what the Windows app runs today

## Project structure
- `docs/` — research, roadmap, specs, ADRs, backlog, mockups.
- `OfflineCPA/` — the app: .NET 8 backend, React frontend, Windows app, docker-compose.

## Running TrueBalance

### The Windows app (end users)

Download `TrueBalance.exe` and `SHA256SUMS` from the [Releases page](https://github.com/veeresh-bikkaneti/TrueBalance/releases) (a release only appears there once the owner publishes it). The exe is unsigned. A SHA-256 checksum file, `SHA256SUMS`, is beside each release. Check your download first: open PowerShell in the download folder, run

```
Get-FileHash TrueBalance.exe -Algorithm SHA256
```

and compare the hash with the `TrueBalance.exe` line in `SHA256SUMS`, ignoring letter case.

Smart App Control on Windows 11 may block an unsigned file, with no "Run anyway" button. A checksum from the same release page catches a damaged download, not a replaced release.

Where Windows shows a SmartScreen warning instead, choose "More info" and "Run anyway". [docs/trust.md](docs/trust.md) explains both.

### Older prototype (not the shipping path)

`OfflineCPA/docker-compose.yml` still starts Postgres, the API, and the Vite frontend. That is not how the Windows app stores books. See [OfflineCPA/walkthrough.md](OfflineCPA/walkthrough.md).

### Development

From the `OfflineCPA` folder:

```
dotnet build OfflineCPA.sln -c Release
dotnet test tests/TrueBalance.Tests
```

Packages are pinned in each project's `packages.lock.json`, and CI restores in locked mode. After you change a package, run a normal `dotnet restore` and commit the changed lock files.

The frontend builds with `npm ci && npm run build` in `OfflineCPA/frontend`. See [OfflineCPA/walkthrough.md](OfflineCPA/walkthrough.md) for the full development loop.

## Contributing

One spec, one draft PR, built in the order in `docs/specs/prompts/INDEX.md`. See [AGENTS.md](AGENTS.md) for the working rules.

## License

Apache License 2.0: use it, change it, share it, and keep the notices. The full text is in [LICENSE](LICENSE). The fonts and libraries we lean on keep their own licenses, listed in [NOTICE](NOTICE). Their full license texts are in [THIRD-PARTY-LICENSES.txt](THIRD-PARTY-LICENSES.txt), which ships beside the download.
