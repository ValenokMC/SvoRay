# SvoRay: notes for working on the code

This repository is public. Everything committed here is visible to anyone: never write secrets,
tokens, personal details, subscription links, server addresses or local machine details into the
code, docs, commits, issues or pull requests. Work in progress is tracked in GitHub (open pull
requests, issues, the `## Unreleased` section of `CHANGELOG.md`), not in this file.

## What it is

A simplified Windows VPN client built on the v2rayN codebase (Xray and sing-box cores). A simple
"phone-shaped" screen (paste a subscription, pick a server, one power button) sits in front of
the full v2rayN interface ("advanced mode"), which stays one click away.

- `src/ServiceLib`: all logic (config generation, subscriptions, routing, updates). SvoRay's own
  code is in `SvoRay*.cs` files (`Common/`, `Handler/`, `Services/`, `Enums/`); the rest is
  v2rayN's and is changed only where the simple flow needs it.
- `src/v2rayN`: the WPF app that ships as `SvoRay.exe`. The simple screen and the mode switch
  live in `Views/MainWindow.xaml(.cs)`.
- `src/v2rayN.Desktop`: v2rayN's Avalonia app. Kept building, not shipped.
- `src/ServiceLib.Tests`: TUnit tests with AwesomeAssertions (`using AwesomeAssertions;` goes
  inside the namespace, so `Should()` binds to it and not to TUnit's own).
- `build/`: `cores.json` pins v2rayN, Xray and sing-box (version, URL, SHA-256); `Publish.ps1`
  builds `dist/SvoRay-<version>-win-x64` with the pinned cores; `Verify-Build.ps1` is the release
  gate (all tests, publish, every generated test config through `xray run -test` and
  `sing-box check`); `BuildInstaller.ps1` makes the Inno Setup installer.

Notable features to keep working: TUN and system-proxy modes, the kill switch (WFP filters,
`SvoRayKillSwitch`/`SvoRayWfp`), game mode, routing rules sent by the subscription (Happ format),
several subscriptions, automatic subscription and routing refresh (`SvoRayAutoUpdate`), and
self-update from GitHub releases with an SHA-256 check (`SvoRayAppUpdate`,
`SvoRayUpdateService`; a running app checks every 6 hours and offers the update in a popup).

## Automation

- `ci.yml`: build and tests on every pull request and push to `main`. Branch protection on `main`
  requires the "Windows builds and tests" check.
- `core-update.yml`: every 6 hours, pins a new stable Xray or sing-box (at least 48 hours old) on a
  bot branch, runs the gate and CI there, and on green moves `main` to it and runs the release.
  On red it opens an issue and nothing reaches `main`.
- `upstream-sync.yml`: weekly, replays a new v2rayN release onto a `bot/upstream-<version>`
  branch and opens an issue for review. It never merges into `main`. Conflicts are resolved by
  Claude Code only when the `CLAUDE_CODE_OAUTH_TOKEN` secret exists, with one attempt per
  upstream version, a limited number of turns and time, and file access only. The prompt is in
  `.github/prompts/upstream-merge.md`. Keep this job narrow and bounded; do not add triggers from
  issues, comments or pull requests.
- `release.yml`: manual or called by the core bot. It runs the gate, builds the installer and ZIP,
  and publishes a GitHub release with notes from `docs/RELEASE_NOTES_<version>_RU.md` or the
  matching `## <version>` section of `CHANGELOG.md` (`build/Get-ReleaseNotes.ps1` fails without
  one).

Pushes made with the workflow token do not trigger other workflows, which is why the bots start
CI and the release with `gh workflow run`.

## Releasing by hand

1. Rename `## Unreleased` in `CHANGELOG.md` to the new version and write
   `docs/RELEASE_NOTES_<version>_RU.md` (Russian, for users).
2. Merge that to `main` with green CI.
3. Run the Release workflow with the version. Afterwards check that the release has
   `SvoRay-<version>-setup.exe`, `SvoRay-setup.exe`, the `win-x64` and source ZIPs and
   `SHA256SUMS.txt` (the in-app updater checks the installer against it).

## Rules for changes

- Small, focused pull requests with tests. No direct pushes to `main`; merge only with green CI
  and the owner's approval.
- Code comments, commit messages and these notes are in English. User-facing strings go into the
  paired RU/EN resource files, never hard-coded. Every user-visible change gets a `CHANGELOG.md`
  entry under `## Unreleased`.
- Subscription data and response headers are untrusted input. Paths read from data SvoRay does
  not control go through `SvoRayPaths` (the app runs elevated).
- CodeQL alerts are fixed, not dismissed. Dismissing one as a false positive needs the owner's
  approval.
- Secrets (such as `CLAUDE_CODE_OAUTH_TOKEN`) are set by the owner; never read, print or ask
  for them.
- Windows PowerShell 5.1 traps that already broke the build: stderr from native tools becomes an
  error record (`$ErrorActionPreference = 'Continue'` around native calls); scripts with non-ASCII
  characters need a UTF-8 BOM; `native | Select-Object -First 1` can stop the process early and
  leave `$LASTEXITCODE = -1` (collect the output first: `@(& tool args)[0]`).

## Trying a build on a real machine

`dist/SvoRay-<version>-win-x64/SvoRay.exe` uses the same data folder (`%LOCALAPPDATA%\SvoRay`) as
the installed app. If the installed SvoRay is running with the VPN on (TUN and the kill switch),
ask the owner to quit it from the tray first, and do not start a test build without their
agreement. Starting the app asks for administrator rights.
