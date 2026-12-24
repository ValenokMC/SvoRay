# SvoRay — Project Status

Last updated: 2026-12-24. Also check live GitHub PRs/issues and `CHANGELOG.md` (`## Unreleased`).

## Current state

- **Latest commit on `main` (before this PR):** `efce938` (2026-12-20, `Merge pull request #157 from ValenokMC/bot/release-sync-0.8.8`).
- **In progress (branch `feat/torrent-direct-bypass`):**
  - Default torrent bypass in Routing (`SvoRayItem.BypassTorrents = true`, toggle on `RoutingPage`). In TUN mode only, adds two independent `direct` rules ahead of domain and subscription rules: known torrent client processes (`SvoRayTorrents.ProcessNames`, 18 Windows executables) and `protocol: ["bittorrent"]`. Proxy mode adds neither rule so manual proxy settings in torrent clients are respected.
  - Verified `SpeedPingTestUrl` defaults to `https://www.google.com/generate_204`; `www.apple.com` is only a manual dropdown option.
  - Covered by unit/config tests (1691 passed, 0 failed) and Release WPF build; live torrent traffic and running WPF UI were not tested on the live PC.
- **Releases shipped:** `0.8.0` (05.12), `0.8.1`–`0.8.2` (06.12), `0.8.3`–`0.8.5` (07.12), `0.8.6`–`0.8.8` (core update bot; synced to `main` via PR #151, #156, #157).
  - Highlights in `0.8.0`–`0.8.5`: full audit P0/most P1 fixes, safe subscription parsing, Kill Switch improvements + expert `SSH to VPN server` toggle (`0.8.5`), core liveness & multi-standby failover, game folder display, icon-only navigation rail (`0.8.4`), FreeTurn 5.1 VK web sign-in, automatic 7-day delayed self-update, routing list off-mode.
- **GitHub automation:** `core-update.yml`, `release.yml`, `ci.yml`, and clean replays in `upstream-sync.yml` run fully autonomously without AI. Claude Code conflict resolution was removed from `upstream-sync.yml` (PR #154; conflicts open a manual-merge issue with `upstream.patch` and `.github/prompts/upstream-merge.md`), and `release.yml` / `upstream-sync.yml` filter CI runs client-side so `action_required` PR runs are found and approved automatically.
- **Open GitHub PRs / issues:** none (PR #151 merged, issue #152 closed).

## Where work stopped

- **Live acceptance checks for `0.8.1`–`0.8.5`:** The owner opted to ship without full live checks on 06–07.12 (`0.8.5` SSH toggle was verified separately for server backup access; remaining scenarios from the `0.8.1`–`0.8.4` audit checklist are still with the owner).
- **Local untracked plans (`docs/plans/`, intentionally not in git):** contain the 57-finding December 2026 audit (`docs/plans/audit-2026-12/00-summary.md`) and future ideas (`android-port.md`, `live-test-0.7.0.md`).

## Next steps & open items

1. Pending audit items awaiting owner implementation/decision:
   - Captive portal sign-in flow and IPv6/hotspot/VM edge cases (audit PR4 / PR9).
   - Strict persistent Kill Switch mode with emergency tray exit.
   - Update package signing (minisign) and 3-hour release hold timer (audit PR11).
   - Data folder `%LOCALAPPDATA%\SvoRay` ACL hardening, PerMonitorV2, HTTP Range resume.
   - Update guide screenshots in `docs/images/` (currently predate icon-only rail).

## Open questions

- Confirm whether live checks on `0.8.1`–`0.8.5` surfaced any issues on mobile hotspots or hotels.
