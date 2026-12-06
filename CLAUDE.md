# SvoRay: notes for working on the code

This repository is public. Everything committed here is visible to anyone. Never write secrets,
tokens, personal details, subscription links, server addresses, VK call links, FreeTurn Client IDs
or local machine details into the code, docs, commits, issues or pull requests. Work in progress
is tracked in GitHub (open pull requests, issues, the `## Unreleased` section of `CHANGELOG.md`),
not in this file.

## What it is

A Windows VPN client built on the v2rayN codebase (Xray and sing-box cores), in one window.
- **Navigation:** on the left: Home (the power button, Proxy/TUN, the server, Kill Switch,
  routing), Servers, Subscriptions, Routing, Network, Bypassing blocks and App, and at the bottom
  Log, Support and "Classic v2rayN".
- **Classic v2rayN:** still opens v2rayN's own windows, with a bar back to SvoRay.
- **Release:** the app ships as `SvoRay.exe`, installed to Program Files and run as administrator.

**Repository layout:**
- `src/ServiceLib`: all logic (config generation, subscriptions, routing, updates, kill switch,
  FreeTurn). SvoRay's own code is in `SvoRay*.cs` files; the rest is v2rayN's and changes only
  where SvoRay needs it.
  - `SvoRaySettingsCatalog` describes which settings a page shows, which are for experts and
    which SvoRay sets itself (read-only).
- `src/v2rayN`: the WPF app.
  - The shell is `Views/MainWindow.xaml` with `MainWindow.SvoRay*.cs`: Shell (navigation, notices,
    frame), TitleBar (own title bar, snap layouts, maximised bounds), App, AutoServer, Routing,
    Subscriptions.
  - The sections are pages in `Views/SvoRay/`, styled by `Resources/SvoRayTheme.xaml` and
    `SvoRayPages.xaml`.
  - Colours come from `SvoRayPalette` (live brushes for the light/dark theme and the accent);
    text sizes from `{common:SvoRayFontSize N}`.
- `src/v2rayN.Desktop`: v2rayN's Avalonia app. Kept building, not shipped.
- `src/ServiceLib.Tests`: TUnit tests with AwesomeAssertions. `using AwesomeAssertions;` goes inside
  the namespace, so `Should()` binds to it and not to TUnit's own.
- `build/`:
  - `cores.json` pins v2rayN, Xray, sing-box and the FreeTurn client (version, URL, SHA-256).
  - `Publish.ps1` builds `dist/SvoRay-<version>-win-x64` with the pinned cores.
  - `Verify-Build.ps1` is the release gate: all tests, publish, and every generated test config
    through `xray run -test` and `sing-box check` (`Test-Cores.ps1`). `Test-FreeTurnClient.ps1`
    runs the pinned FreeTurn client's `-h` (offline) and fails if its help lacks a flag that
    `SvoRayFreeTurnLink.BuildArguments` passes.
  - `BuildInstaller.ps1` makes the Inno Setup installer.
  - `tests/` holds plain PowerShell tests for the release scripts (CI runs them).

**Features to keep working:**
- TUN and system-proxy modes.
- The kill switch (WFP filters: `SvoRayKillSwitch`, `SvoRayWfp`).
- Game mode (game folders go direct in TUN).
- Routing rules sent by the subscription (Happ format).
- Several subscriptions with automatic refresh (`SvoRayAutoUpdate`), and per-subscription
  "Auto (fastest)" (`SvoRayAutoServer`).
- FreeTurn: WireGuard through a VK call relay, the bundled client, and the VK sign-in in a WebView2
  window.
- Self-update from GitHub releases with an SHA-256 check (`SvoRayAppUpdate`); a running app checks
  every 6 hours.

**Cores** run only from the program folder (`Utils.GetCoreBinPath`). `SvoRayCoreGuard` refuses an
exe whose folder non-administrators can change; the data folder `%LOCALAPPDATA%\SvoRay` holds only
data.

## Releases and automation

Releases are made only from the `release` branch, at a tested commit. `main` holds work in
progress. A ruleset on `release` forbids deleting it and non-fast-forward pushes.

- **`ci.yml`:** build and tests on every pull request and push to `main` (and the release-script
  tests). Branch protection on `main` requires "Windows builds and tests".
- **`release.yml`:** run by hand ("Use workflow from: main", `ref` = `release`, optionally `sha` and
  `version`) or called by the bots.
  - It builds that commit with a read-only token and publishes in environment `release`.
  - The notes are `docs/RELEASE_NOTES_<version>_RU.md` if present, otherwise the CHANGELOG section.
  - It renames `## Unreleased` on `release`, then opens a PR that brings the section to main
    (`Copy-ReleaseToMain.ps1`, which also drops the shipped entries from main's Unreleased). It
    approves that PR's own CI run (one opened by the workflow token waits for approval), merges
    once CI passes, and otherwise leaves the PR for a person.
  - It refuses a commit the latest release already contains.
- **`core-update.yml`:** every 6 hours.
  - When a new stable Xray, sing-box or FreeTurn client has been out for at least 48 hours, it
    pins it on top of `release`, runs the gate and CI, fast-forwards `release` and releases.
  - The FreeTurn client moves only within its pinned major version. A new major version (client
    5.0 replaced the captcha with a VK sign-in) is never pinned by the bot: it opens one issue,
    and a person adapts SvoRay and pins it by hand.
  - On red it opens an issue and nothing ships.
- **`upstream-sync.yml`:** weekly.
  - A newer stable v2rayN that has been out 48 hours and replays onto `release` without conflicts
    (`git apply -3` with no overlapping hunks) is gated, released, and brought to main through a
    bot PR.
  - Conflicts go to Claude Code, if the `CLAUDE_CODE_OAUTH_TOKEN` secret exists: one bounded
    attempt per version, with file access only.
  - Claude's result, hunks that did not apply, and any red check end in a branch and an issue for
    a person. They are never released.
  - Keep this job narrow; do not add triggers from issues, comments or pull requests.

Pushes and merges made with the workflow token do not start other workflows, so the bots start CI
and the release with `gh workflow run`. Details: `CONTRIBUTING.md`.

## Releasing by hand

1. Make sure `CHANGELOG.md` `## Unreleased` lists the changes, and write
   `docs/RELEASE_NOTES_<version>_RU.md` (Russian, for users; template in
   `docs/release-notes-template.md`). Merge that to `main` with green CI.
2. Open a PR `main` → `release`, wait for CI, and merge it (a merge commit). That merge is the
   decision to ship. Before releasing, compare `CHANGELOG.md` on `release` with `main`'s: for 0.7.2 git
   merged it without a conflict but replaced `## Unreleased` with a second copy of an old section.
3. Run the Release workflow from main with `ref=release`, the merge commit as `sha`, and the
   version.
4. Afterwards, check the release files:
   - `SvoRay-<version>-setup.exe` and `SvoRay-setup.exe`;
   - the `win-x64` and source ZIPs;
   - `SHA256SUMS.txt`.

   The bot merges its CHANGELOG PR to main by itself; merge it by hand only if the run warns that
   it could not.

## Rules for changes

- Small, focused pull requests with tests. No direct pushes to `main` or `release`.
- Code comments, commit messages and these notes are in English.
- User-facing strings go into the paired RU/EN resource files (`ResUI.resx`, `ResUI.ru.resx`, and
  `ResUI.Designer.cs`), never hard-coded.
- Every user-visible change gets a `CHANGELOG.md` entry under `## Unreleased`.
- Subscription data, FreeTurn links and response headers are untrusted input. Paths read from data
  SvoRay does not control go through `SvoRayPaths`, because the app runs elevated.
- `src/Directory.Packages.props` and the other v2rayN files follow upstream. Don't bump shared
  package versions here (dependabot only watches GitHub Actions and SvoRay's own packages). Each
  such edit makes the next upstream replay conflict and stop for a person.
- CodeQL alerts are fixed, not dismissed. Dismissing one as a false positive needs the owner's
  approval.
- Secrets (such as `CLAUDE_CODE_OAUTH_TOKEN`) are set by the owner; never read, print or ask for
  them.
- Windows PowerShell 5.1 traps that already broke the build:
  - stderr from native tools becomes an error record, so wrap native calls in
    `$ErrorActionPreference = 'Continue'`;
  - scripts with non-ASCII characters need a UTF-8 BOM;
  - `native | Select-Object -First 1` can stop the process early and leave `$LASTEXITCODE = -1`,
    so collect the output first: `@(& tool args)[0]`.

## Trying a build on a real machine

`build/BuildInstaller.ps1` makes an installer that installs over the user's SvoRay. A build
shares the data folder (`%LOCALAPPDATA%\SvoRay`) with the installed app.

Before installing or starting a test build, ask the owner. They usually run the VPN with TUN and
the kill switch. Never turn the VPN on or off yourself; the owner decides its state. The app runs
as administrator, so UI automation needs an elevated helper, which the owner has to approve.
