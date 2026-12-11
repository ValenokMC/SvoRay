# SvoRay

Windows VPN client built on the v2rayN codebase (Xray and sing-box cores) in a single focused WPF window, distributed via public GitHub releases (`ValenokMC/SvoRay`, GPL-3.0).

## Language

- Communicate with the owner in Russian, plain everyday words.
- Code, comments, commit messages, and agent docs (`AGENTS.md`, `docs/STATUS.md`) are in English.
- All user-facing UI strings belong in paired resource files (`ResUI.resx`, `ResUI.ru.resx`, and `ResUI.Designer.cs`) — never hard-code UI strings in XAML or C#.

## Owner & context

- **Public repository.** Everything committed here is visible to anyone. Never write personal names, customer names, secrets, tokens, subscription links, server addresses, VK call links, FreeTurn Client IDs, or local Windows user profile or drive paths into code, docs, commits, issues, or PRs.
- Keep `docs/plans/` and `internal/` untracked (never commit local plans or working notes).

## Layout

- `src/ServiceLib/` — core logic (config generation, subscriptions, routing, updates, kill switch, FreeTurn). SvoRay's own code lives in `SvoRay*.cs`; `SvoRaySettingsCatalog` describes page settings. Minimize edits to upstream v2rayN files.
- `src/v2rayN/` — WPF app shell (`Views/MainWindow.xaml`, `MainWindow.SvoRay*.cs`, `Views/SvoRay/`, `Resources/SvoRayTheme.xaml`, `SvoRayPages.xaml`, `SvoRayPalette`, `{common:SvoRayFontSize N}`).
- `src/v2rayN.Desktop/` — upstream Avalonia app (kept building, not shipped).
- `src/ServiceLib.Tests/` — TUnit tests with AwesomeAssertions (`using AwesomeAssertions;` must stay inside the namespace so `Should()` binds to AwesomeAssertions).
- `build/` — `cores.json` (pinned v2rayN, Xray, sing-box, FreeTurn), `Publish.ps1`, `Verify-Build.ps1`, `Test-Cores.ps1`, `Test-FreeTurnClient.ps1`, `BuildInstaller.ps1`, `SvoRay.iss`, `tests/` (PowerShell release-script tests).
- `docs/guide/ru/`, `docs/guide/en/` — bilingual user guides; `docs/RELEASE_NOTES_<version>_RU.md` — release notes; `docs/SECURITY_AUDIT.md`.

## Stack & commands

Targets Windows 10/11 and .NET 10; installer builds require Inno Setup 6.

```powershell
dotnet restore .\src\ServiceLib.Tests\ServiceLib.Tests.csproj
dotnet test --project .\src\ServiceLib.Tests\ServiceLib.Tests.csproj -c Release
.\build\BuildInstaller.ps1 -Version <version>
.\build\Verify-Build.ps1 -Version <version>
```

## Rules

- **Never push directly to `main` or `release`.** Work in small, focused feature branches via PRs with tests.
- **Releases come only from `release`**, triggered via `release.yml` or by merging `main` → `release` (merging to `release` is the decision to ship; compare `CHANGELOG.md` carefully before merging).
- **Automated bots:** `core-update.yml` pins new Xray/sing-box/minor FreeTurn 5.x releases; `upstream-sync.yml` replays v2rayN releases (major FreeTurn updates and merge conflicts open issues for a human).
- **Upstream compatibility:** Do not bump shared package versions in `src/Directory.Packages.props` or edit upstream v2rayN files unnecessarily (breaks weekly upstream replay).
- **Security & input:** Treat subscription data, FreeTurn links, and response headers as untrusted input; route external paths through `SvoRayPaths` (the app runs elevated). Fix CodeQL alerts — never dismiss as false positive without owner approval.
- **Live PC safety:** Never toggle the owner's PC VPN on or off. Ask before installing or running a test build on the live machine (test builds share `%LOCALAPPDATA%\SvoRay`). Never open the installed "SvoRay" app while a test build is running (it will tear down the test TUN adapter).
- **Distribution:** Do not promote SvoRay publicly (articles, forums, directories) — shared person-to-person only.
- **Windows PowerShell 5.1 traps:** Wrap native tools in `$ErrorActionPreference = 'Continue'`, save scripts with non-ASCII chars with UTF-8 BOM, and collect output into variables before slicing (`@(& tool args)[0]`) to avoid `-1` exit codes.
- **Screenshots:** `docs/images/` must use fictional data at `560×780` optimized PNG. Every visible change needs a `CHANGELOG.md` entry under `## Unreleased` and matching updates to `docs/guide/{ru,en}`.

## Secrets

- Repository secrets (e.g., `CLAUDE_CODE_OAUTH_TOKEN`) are configured by the owner in GitHub Settings; never read, ask for, or print them. Local runtime config/credentials live in `%LOCALAPPDATA%\SvoRay` (git-ignored).

## Workflow

- Branch off `main` → small PR with tests + `CHANGELOG.md` update → green CI (`Windows builds and tests`) → merge PR. No AI authorship lines in commits or PRs. Never use `--no-verify` or `force push`.

## Status

- Read `docs/STATUS.md` first (alongside open GitHub PRs/issues and `CHANGELOG.md` `## Unreleased`); update `docs/STATUS.md` at the end of every work session.

## Tool-specific notes

- `.claude/settings.local.json` contains local tool settings (untracked). Other agents use this `AGENTS.md` directly (`CLAUDE.md` and `GEMINI.md` point here).
