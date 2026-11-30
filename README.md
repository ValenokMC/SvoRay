<div align="center">

<img src="assets/social-preview.png" alt="SvoRay — one-click Windows VPN client with a simple Russian and English interface" width="960">

# SvoRay

**A simplified Windows VPN client built on the open-source [v2rayN](https://github.com/2dust/v2rayN) 7.25.6 codebase.**<br>
**Paste your own subscription, pick a server, press one button.**

[![Release](https://img.shields.io/github/v/release/ValenokMC/SvoRay?style=flat-square&logo=github&label=release&color=1f6feb)](https://github.com/ValenokMC/SvoRay/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/ValenokMC/SvoRay/total?style=flat-square&logo=github&label=downloads&color=2ea043)](https://github.com/ValenokMC/SvoRay/releases)
[![CI](https://github.com/ValenokMC/SvoRay/actions/workflows/ci.yml/badge.svg)](https://github.com/ValenokMC/SvoRay/actions/workflows/ci.yml)
[![License](https://img.shields.io/badge/license-GPL--3.0-fd7e14?style=flat-square)](LICENSE)
[![Built on v2rayN](https://img.shields.io/badge/built_on-v2rayN_7.25.6-8957e5?style=flat-square)](https://github.com/2dust/v2rayN)

[![Windows](https://img.shields.io/badge/Windows_10%2F11-supported-0078D4?style=flat-square)](#install)
[![Cores](https://img.shields.io/badge/cores-Xray_·_sing--box-6e7681?style=flat-square)](#what-it-does)
[![Support](https://img.shields.io/badge/support-open_an_issue-1f6feb?style=flat-square&logo=github&logoColor=white)](SUPPORT.md)
[![Telegram](https://img.shields.io/badge/telegram-@SupporBiBot-229ED9?style=flat-square&logo=telegram&logoColor=white)](https://t.me/SupporBiBot?start=svoray)

**English** · [Русский](README_RU.md) · [Changelog](CHANGELOG.md) · [Releases](https://github.com/ValenokMC/SvoRay/releases) · [Support](SUPPORT.md)

[**Download SvoRay for Windows →**](https://github.com/ValenokMC/SvoRay/releases/latest/download/SvoRay-setup.exe)<br>
Windows 10/11 x64 · installer and portable ZIP · no account required

</div>

---

You paste your own subscription link or a single profile, pick a server, and press one button. Everything else — TUN routing, DNS, adapter selection — is configured for you. The full v2rayN interface stays one click away for anything the simple screen does not cover.

> ⭐ If SvoRay makes v2rayN easier for you, star the repository. It helps other Windows users find
> the project without ads or paid promotion.

## Why SvoRay

SvoRay is for people who already have a v2rayN-compatible subscription but do not want to manage
the full client every day. It keeps the proven v2rayN, Xray and sing-box foundation and adds a
focused front screen for the actions that matter most.

| You want to… | SvoRay simple screen | Full v2rayN interface |
| --- | --- | --- |
| Connect for everyday use | One power button | Available in one click |
| Choose a server | Compact profile selector | Full profile table and groups |
| Route selected domains | Guided domain list and Russia preset | Complete routing editor |
| Diagnose or tune the core | Basic latency and exit checks | All advanced controls |

SvoRay is not a subscription seller and does not lock you into a provider. Bring your own
subscription or profile and keep the option to use every upstream v2rayN setting.

## What it does

- one screen: connection status, a power button, a profile selector
- Russian and English simple interfaces, selected in the header and applied after restart
- imports an HTTPS subscription or an individual `vless://`, `hysteria2://` and other links v2rayN supports
- **WireGuard and Cloudflare WARP**: choose a `.conf` file or paste the config; WARP configs made for AmneziaWG (`Jc`, `Jmin`, `Jmax`, `I1`–`I5`) connect too, with the decoys sent before every handshake
- two connection modes: TUN for the whole system, or the Windows system proxy
- a domain list that decides what the VPN carries: everything except the list, or the list only
- **Kill Switch**: while the VPN is on, the internet works only through it — nothing goes out directly while it connects or after it drops; the local network stays reachable, and closing SvoRay brings the normal internet back at once
- **start with Windows**: at sign-in SvoRay starts in the tray without a UAC prompt and connects
- **game mode**: games from Steam, Epic, Battle.net, EA app, Rockstar, GOG, Ubisoft, Riot, Lesta, HoYoPlay, Xbox and Roblox, plus folders you add yourself, go direct with your normal ping while Discord and everything else stay on the VPN — one switch, even mid-connection
- **rules from the server**: the routing profile your subscription sends in the Happ format (the one Happ and INCY use on the phone) applies on Windows too
- several subscriptions side by side: add, replace or remove one from the server row; each server shows which subscription it comes from
- traffic used and left on the selected server's subscription, when the provider reports it
- updates itself from GitHub releases, checking the installer's SHA-256 first
- picks the active Ethernet/Wi-Fi adapter and local IPv4 automatically
- excludes the selected server's IP from TUN so traffic cannot loop
- Cloudflare DNS: `1.1.1.1` and `https://1.1.1.1/dns-query`
- tray icon that shows state by shape, not only by colour
- latency check for the selected profile, and a live check of the running tunnel that reports the exit country
- a support button that uses the subscription provider's safe HTTP/HTTPS/Telegram link or falls back to GitHub Issues
- the complete v2rayN interface for manual settings and diagnostics

## What it does not do

SvoRay routes your traffic through a server you supply. It does not provide anonymity, and it cannot guarantee the absence of leaks. It comes with no servers — you bring your own subscription.

## Install

1. Download the installer: <https://github.com/ValenokMC/SvoRay/releases/latest/download/SvoRay-setup.exe> always gives the latest version (the same file as `SvoRay-<version>-setup.exe` in [Releases](../../releases)).
2. Optionally verify the download against `SHA256SUMS.txt` published with the release:

   ```powershell
   Get-FileHash .\SvoRay-setup.exe -Algorithm SHA256
   ```

   The build is not signed with a commercial certificate, so comparing the hash is the only way to confirm you got the right file.
3. Run the installer. **Windows SmartScreen may warn about an "Unknown publisher"** — same reason: no commercial signature. Choose *More info* → *Run anyway* if you decide to continue.
4. Confirm the UAC prompt. Administrator rights are required because TUN mode does not work without them.

A Start-menu shortcut is created. No desktop shortcut.

## First run

1. Launch SvoRay and confirm the UAC prompt.
2. The first launch follows the Windows UI language. Use **RU / EN** in the header to save another
   language, then restart SvoRay as the notice says.
3. Paste your subscription link or a single profile into the field and press **Import / Импортировать**.
4. The form is replaced by a profile selector, and the first usable profile is selected automatically.
5. Pick a mode: **Proxy / Прокси** covers applications that honour the Windows system proxy, mostly browsers; **TUN** covers all of the computer's traffic and is the default. The **i** icon next to the switch explains the difference.
6. Press the power button. Press it again to disconnect.
7. **Check / Проверить** in the server row measures latency for the selected profile. Above the row, **↻** refreshes every subscription, **Add / Добавить** adds another subscription or server, **Replace / Заменить** swaps the selected server's source for a new link, and **…** removes a subscription or a single server.
8. **Game mode / Игровой режим** sends games past the VPN while everything else stays on it. It matters in *TUN* mode; in *Proxy* mode games bypass the VPN anyway.
9. **Routing / Маршрутизация** edits the domain list and your own game folders. Type `example.com`; subdomains are matched too, a whole list can be pasted at once, and the Russia preset fills in sites that commonly refuse a foreign address. DNS for a listed domain takes the same path as its traffic. **Rules from the server** applies the subscription's own routing profile; your list takes priority over it.
10. **Support / Поддержка** (the question-mark icon) opens the provider link supplied by the subscription, or GitHub Issues when none is available.
11. The settings icon opens the full v2rayN interface.

## Update

The button at the bottom left checks SvoRay's GitHub releases once a day and on click. When a newer release is out it reads **Update to X.Y.Z**: SvoRay downloads that release's installer, checks it against the release's `SHA256SUMS.txt`, turns the VPN off, closes and installs the update, then starts again.

You can also run the new installer over the current version yourself. Settings, subscriptions and profiles are kept. The installer closes the running client and core before replacing files.

## Uninstall

*Settings* → *Apps* → *SvoRay* → *Uninstall*. The uninstaller asks separately whether to delete your settings, subscriptions and profiles; by default it keeps them.

## Where your data is stored

```
%LOCALAPPDATA%\SvoRay
```

**This folder contains your subscription URL and profile credentials in clear text.** Do not send it to anyone and do not attach it to bug reports. Attach only the relevant lines from `guiLogs`, after checking them.

Because the client runs elevated, `%LOCALAPPDATA%` belongs to the account used to elevate. With an ordinary UAC confirmation by the same user, that is their own profile.

## Build from source

Requires the .NET 10 SDK and Inno Setup 6 (`winget install --id JRSoftware.InnoSetup`).

```powershell
.\build\BuildInstaller.ps1
```

The script publishes a self-contained build, adds the v2rayN/Xray/sing-box/geodata components, and produces the installer, a portable ZIP, a source ZIP and `SHA256SUMS.txt` in `dist`.

Every component is pinned in [`build/cores.json`](build/cores.json): the official v2rayN bundle (geodata, rule sets, helpers), Xray and sing-box, each with its download and SHA-256. The build downloads them, checks the hashes and the versions the binaries report, and caches them in `dist\.cores`. `-CoreSource` still takes an unpacked v2rayN release instead of the pinned bundle.

`.\build\Verify-Build.ps1 -Version <x.y.z>` is the gate every release goes through: all tests, a release publish, and every config SvoRay generates for each protocol run through the cores that publish ships (`xray run -test`, `sing-box check`).

### Automatic updates

- **Two branches.** `main` is where work happens and may hold unfinished changes; `release` is what ships: the last release, the core bumps and clean v2rayN updates the bots landed, and `main` once it is merged in to be released. Nothing is ever released from `main`.
- **Core update** (`.github/workflows/core-update.yml`, every 6 hours): the newest stable Xray or sing-box release that has stood for 48 hours is pinned on a bot branch from `release`, checked by the gate (read-only token) and CI, fast-forwarded onto `release` and released from exactly that commit as the next patch version. If the release fails, the next run releases again while `release` carries cores no release has shipped. Running copies of SvoRay check for releases every 6 hours and offer the update in a window (or a Windows notification from the tray). A core that fails opens an issue naming the failed step and ships nowhere.
- **Upstream v2rayN** (`.github/workflows/upstream-sync.yml`, weekly): the newest stable v2rayN release that has stood for 48 hours (the same rule as the cores) is replayed onto `src/`, three-way, on the tip of `release` and on `main`. **Clean on `release`** (every hunk applies, no conflict): the bot moves the v2rayN pin, adds a line in English and Russian under the CHANGELOG's `## Unreleased`, runs the gate and CI on a bot branch, fast-forwards `release` and releases exactly that commit as the next patch version, like a core bump. Then `main` gets the same replay as a pull request, which the bot merges once CI passes on it (the repository has auto-merge off, so the bot waits for CI itself; `main`'s protection still decides). A red check releases nothing and opens an issue naming the step; if the release itself fails, the next run releases `release` again while it carries a v2rayN no release has shipped. **Anything else waits for a person and ships nothing by itself:** a result that is clean on `main` only is checked and pushed to `bot/upstream-<version>` with an issue to review and merge it. When files conflict with SvoRay's own changes and the repository has a `CLAUDE_CODE_OAUTH_TOKEN` secret (a Claude subscription token from `claude setup-token`), Claude Code resolves them on `main`. It can only read and edit files under `src/`, following [`.github/prompts/upstream-merge.md`](.github/prompts/upstream-merge.md). The bot then checks that no conflict marker is left, runs the same gate and CI, and opens an issue with Claude's report for review; a merge Claude resolved is never released by the bot. Without the secret, or for hunks that did not apply at all, the files are listed in an issue with the patch. The jobs that build upstream's code or run Claude have a read-only token; separate jobs without builds check their patches against the paths they may touch and the tree that was tested, then push them, move `release` (only in the `release` environment, only by fast-forward) and open the pull request.
- **Release** (`.github/workflows/release.yml`): builds, checks and publishes one commit of `release` (its tip by default) and tags exactly that commit. The build runs with a read-only token; a separate job that runs no repository code checks the files against `SHA256SUMS.txt` and publishes them. It picks the version (the next patch unless you give one), publishes the CHANGELOG's `## Unreleased` section as the notes and then renames it on `release` to the version. Afterwards `main` gets a pull request with the new core pins and the released CHANGELOG section only. To ship `main`, merge it into `release` and run Release (Run workflow, from `main`). Core update, the upstream sync and Release share one lock, so only one of them runs at a time. GitHub keeps one waiting run per lock: a run that starts while another one waits replaces the waiting one.

## Status

Version 0.5.0. What changed in each version: [CHANGELOG.md](CHANGELOG.md). Detailed 0.5.0
notes: [docs/RELEASE_NOTES_0.5.0_RU.md](docs/RELEASE_NOTES_0.5.0_RU.md) (Russian).

A pre-publication security audit has been completed — see [docs/SECURITY_AUDIT.md](docs/SECURITY_AUDIT.md) for scope, findings, fixes and remaining risks. Notable fixes it produced: the downloaded subscription payload no longer reaches the log files, and profile links are kept out of the on-screen notice stream.

Verified for 0.5.0: Release build and installer, 213/213 unit tests (server routing profile parsing and filtering, geo categories, every game-launcher format, junctions and too-broad folders, rule order, generated Xray and sing-box configs, traffic header, GitHub release parsing and SHA-256 checks, subscription labels and duplicates, RU/EN resources, the one-off switch of upgraded installations to TUN). The update was checked against the real GitHub release: download and SHA-256 match. The new screens were run against a production subscription: import, update, the traffic line, the server-rules marker, the game-mode switch and the routing window.

Not verified in a live 0.5.0 session: connecting with the new build and the connecting/on/error colours, game mode inside an actual game, smoothness on a monitor above 60 Hz, and upgrading over 0.4.0 with this installer.

Known open defect: a single unexplained `OutOfMemoryException` was observed once, raised while the thread pool was creating a worker thread. It has not been reproduced. If the client hangs or exits unexpectedly, please do not close the process — capture a dump first and open an issue.

## Frequently asked questions

### Does SvoRay include VPN servers?

No. SvoRay is a client for your own subscription or individual profile. It does not sell or bundle
access to third-party servers.

### Why does it request administrator rights?

TUN mode needs elevated rights to route system traffic. Proxy mode is also available, but the app
currently starts elevated so both modes can be selected without relaunching it.

### Is the installer signed?

Not with a commercial code-signing certificate. Windows SmartScreen may therefore show
“Unknown publisher.” Verify the installer against the `SHA256SUMS.txt` file attached to the same
release before running it.

### Can I still use advanced v2rayN settings?

Yes. The settings button opens the complete v2rayN interface for diagnostics and manual tuning.

## Help SvoRay grow

- Star the repository if the focused interface is useful to you.
- Share a reproducible bug or idea through [Issues](https://github.com/ValenokMC/SvoRay/issues).
- Ask usage questions in [Discussions](https://github.com/ValenokMC/SvoRay/discussions).
- Improve code, documentation or translations using [CONTRIBUTING.md](CONTRIBUTING.md).
- Use the ready-made bilingual copy and images in the [community sharing kit](docs/SHARE_SVORAY.md).

## License

GPL-3.0. The complete corresponding source is published with every binary release as `SvoRay-<version>-source.zip`.

See [LICENSE](LICENSE), [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md), and the upstream project: <https://github.com/2dust/v2rayN>.

SvoRay is an independent fork. It is not affiliated with or endorsed by the v2rayN project.
