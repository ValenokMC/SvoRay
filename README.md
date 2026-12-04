<div align="center">

<img src="assets/social-preview.png" alt="SvoRay — a one-button VPN client for Windows" width="960">

# SvoRay

**A VPN client for Windows: paste your own subscription, pick a server, press one button.**<br>
Built on the open-source [v2rayN](https://github.com/2dust/v2rayN) with the Xray and sing-box
cores — one simple window in Russian and English instead of dozens of settings.

[![Release](https://img.shields.io/github/v/release/ValenokMC/SvoRay?style=flat-square&logo=github&color=1f6feb)](https://github.com/ValenokMC/SvoRay/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/ValenokMC/SvoRay/total?style=flat-square&logo=github&color=2ea043)](https://github.com/ValenokMC/SvoRay/releases)
[![CI](https://github.com/ValenokMC/SvoRay/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/ValenokMC/SvoRay/actions/workflows/ci.yml)
[![Last commit](https://img.shields.io/github/last-commit/ValenokMC/SvoRay?style=flat-square&label=last%20commit&color=6e7681)](https://github.com/ValenokMC/SvoRay/commits/main)
[![License](https://img.shields.io/badge/license-GPL--3.0-fd7e14?style=flat-square)](LICENSE)
[![Windows](https://img.shields.io/badge/Windows_10%2F11-x64-0078D4?style=flat-square)](#install)

[**Download SvoRay for Windows →**](https://github.com/ValenokMC/SvoRay/releases/latest/download/SvoRay-setup.exe)<br>
<sub>Windows 10/11 x64 · free · no account needed</sub>

[Русский](README_RU.md) · **English** · [Guide](docs/guide/en/README.md) · [Changelog](CHANGELOG.md) · [Support](SUPPORT.md)

</div>

---

> SvoRay has no servers of its own. It connects to the subscription or server that **your** VPN
> provider gave you, and sells nothing.

<p align="center">
  <img src="docs/images/en/hero.png" alt="SvoRay Home in the dark and the light theme" width="820">
</p>

## Features

- **One button.** A big power button, the server and its ping on one screen.
- **TUN or Proxy.** All of the computer's traffic through the VPN, or only browsers through the
  system proxy.
- **Subscriptions that update themselves.** "Auto (fastest)" keeps to the subscription's fastest
  server and leaves one that went down. Several at once, traffic left and expiry, a QR code to
  share. Single `vless://`, `hysteria2://` and other servers, WireGuard and Cloudflare WARP.
- **Game mode.** Games from Steam, Epic, Battle.net, Riot and other launchers go direct with their
  normal ping, while Discord and the browser stay on the VPN. You can see which games were found.
- **Kill Switch.** While the VPN is on, the internet works only through it, so nothing leaks when
  it drops. The local network stays reachable.
- **Routing.** Rules from the server (Happ format), your own domain list and a Russia preset, so
  banks and government sites open directly.
- **Bypassing blocks.** TLS fragmentation and fingerprint disguise, and FreeTurn: a connection
  through VK calls for when the mobile operator lets only whitelisted sites through.
- **Made for every day.** Light, Dark or "As in Windows" (the default) theme, your own accent
  colour and font size, start with
  Windows without a UAC prompt, updates from GitHub releases checked with SHA-256.
- **Nothing hidden.** The full v2rayN interface is one click away, under "Classic v2rayN".

## Install

1. Download [**SvoRay-setup.exe**](https://github.com/ValenokMC/SvoRay/releases/latest/download/SvoRay-setup.exe);
   the link always points at the latest version.
2. Run it and allow it to make changes.
3. If Windows shows **SmartScreen** "Unknown publisher", press **"More info" → "Run anyway"**.
   SvoRay has no paid code-signing certificate; check the file against `SHA256SUMS.txt` from the
   same release.
   Windows on ARM64 is not supported: the installer refuses it, because the TUN driver is x64 only.
   If your antivirus quarantines `xray.exe` or `sing-box.exe` (the connection then fails to
   start), add the SvoRay folder to its exclusions and reinstall.
4. SvoRay goes into `Program Files` and runs **as administrator**: TUN mode and the Kill Switch
   need it.

SvoRay updates itself and asks when a new version is out. Details:
[Install, update and uninstall](docs/guide/en/install.md).

## Quick start

1. Copy your provider's subscription link (`https://…`) or a server link (`vless://…`).
2. On Home, paste it into "Subscription link or profile" and press **"Import"**.
3. Pick the mode: **TUN** (the whole computer, the default) or **Proxy** (browsers).
4. Press the **power button**: "VPN is on".
5. Press **"Ping"**: with the VPN on, SvoRay checks that traffic leaves through the server and
   shows the exit country.

## Guide

Step by step, with pictures: **[docs/guide/en](docs/guide/en/README.md)**

| | |
| --- | --- |
| [Install and update](docs/guide/en/install.md) | [Game mode](docs/guide/en/game-mode.md) |
| [First connection](docs/guide/en/first-connection.md) | [Kill Switch](docs/guide/en/kill-switch.md) |
| [Proxy or TUN](docs/guide/en/connect.md) | [Routing](docs/guide/en/routing.md) |
| [Servers and ping](docs/guide/en/servers.md) | [Network and Bypassing blocks](docs/guide/en/network-bypass.md) |
| [Subscriptions](docs/guide/en/subscriptions.md) | [FreeTurn](docs/guide/en/freeturn.md) |
| [App settings](docs/guide/en/settings.md) | [Log and support](docs/guide/en/log-support.md) |
| **[Troubleshooting and FAQ](docs/guide/en/faq.md)** | |

<p align="center">
  <img src="docs/images/en/servers-dark.png" alt="The Servers section" width="270">
  <img src="docs/images/en/routing-games-dark.png" alt="Game mode: the games found" width="270">
  <img src="docs/images/en/app-light.png" alt="The App section in the light theme" width="270">
</p>

## Security and privacy

- **Your data stays with you.** Subscriptions, servers and settings live in
  `%LOCALAPPDATA%\SvoRay`. There is no telemetry. SvoRay goes online only to do its job: your
  server, downloading subscriptions and rules, delay and exit-country checks, and checking GitHub
  for new versions.
- **Never send anyone** that folder, a subscription link or a server link: they hold your keys.
- **The Xray and sing-box cores** come with SvoRay in pinned, tested versions, and run only from a
  folder that only administrators can change.
- **Updates** are downloaded only from this repository's releases and checked with SHA-256.
- **SvoRay does not make you anonymous.** It sends your traffic through the server you picked;
  how far that server can be trusted depends on its owner.

What was checked before publishing: [docs/SECURITY_AUDIT.md](docs/SECURITY_AUDIT.md) (Russian).
Vulnerabilities: report [privately](SECURITY.md).

## Support

- Questions about your server, subscription or payment go to your provider.
- A bug in SvoRay: [open a bug report](https://github.com/ValenokMC/SvoRay/issues/new?template=bug_report.yml)
  (remove server addresses and links first).
- A "how do I" question: [Discussions](https://github.com/ValenokMC/SvoRay/discussions).
- No GitHub account: [Telegram: @SupporBiBot](https://t.me/SupporBiBot?start=svoray).

More in [SUPPORT.md](SUPPORT.md).

## Credits

SvoRay stands on the shoulders of open-source projects:

- [**v2rayN**](https://github.com/2dust/v2rayN) — the client SvoRay is built on;
- [**Xray-core**](https://github.com/XTLS/Xray-core) and [**sing-box**](https://github.com/SagerNet/sing-box) — the cores that carry the traffic;
- [**free-turn-proxy**](https://github.com/hackdiaz-dev/free-turn-proxy) — the FreeTurn client;
- [**Microsoft Edge WebView2**](https://www.nuget.org/packages/Microsoft.Web.WebView2) — the VK captcha window for FreeTurn.

The full list with licences is in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

## For developers

Building, tests and conventions are in [CONTRIBUTING.md](CONTRIBUTING.md). In short: .NET SDK 10
and Inno Setup 6; `.\build\BuildInstaller.ps1` builds the installer. Releases are cut from the
`release` branch; development happens on `main`.

## Licence

[GPL-3.0](LICENSE), like v2rayN. Each release carries the full source code of that version.

> ⭐ If SvoRay is useful to you, star the repository; that is how other people find it, without ads.
