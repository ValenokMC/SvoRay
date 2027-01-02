# SvoRay — Project Status

Last updated: 2027-01-02. Also check live GitHub PRs/issues and `CHANGELOG.md` (`## Unreleased`).

## Current state

- **Local branch `fix/wintun-stuck-recovery`** adds marker-based adapter cleanup, bounded
  release waits, Wintun exit detection and a guarded one-time service reset. Review fixes
  use live device presence for switching, restore the reboot notice after reset failure,
  suppress duplicate tray notices and recognize Russian Windows errors.
  Release tests passed (1,736 passed, 5 skipped), and the WPF Release build succeeded.
  Windows service and device operations were tested with a fake host only. Live VPN,
  installer and banner behavior still need isolated Windows acceptance testing.

## Previous status (2026-12-24)

- **Latest commit on `main` (before this PR):** `fd47105` (2026-12-24, release sync #162 for 0.8.9).
- **Current PR (`fix/xray-flat-outbound-settings`, addresses #163):** Convert legacy
  single-server settings for six protocols in JSON subscriptions and saved configs.
  Preserve flat values and Shadowsocks UDP and IV options. Leave multiple servers or
  users intact. All 43 Xray fixtures passed on 26.11.9 and 26.12.22. Core pins are unchanged.
- **Releases shipped:** `0.8.0` (05.12), `0.8.1`–`0.8.2` (06.12), `0.8.3`–`0.8.5` (07.12), `0.8.6`–`0.8.8` (core update bot), `0.8.9` (24.12, default torrent bypass in TUN mode).
  - Highlights in `0.8.0`–`0.8.5`: full audit P0/most P1 fixes, safe subscription parsing, Kill Switch improvements + expert `SSH to VPN server` toggle (`0.8.5`), core liveness & multi-standby failover, game folder display, icon-only navigation rail (`0.8.4`), FreeTurn 5.1 VK web sign-in, automatic 7-day delayed self-update, routing list off-mode.
- **GitHub automation:** `core-update.yml`, `release.yml`, `ci.yml`, and clean replays in `upstream-sync.yml` run fully autonomously without AI. Claude Code conflict resolution was removed from `upstream-sync.yml` (PR #154; conflicts open a manual-merge issue with `upstream.patch` and `.github/prompts/upstream-merge.md`), and `release.yml` / `upstream-sync.yml` filter CI runs client-side so `action_required` PR runs are found and approved automatically.
- **Core update:** Issue #163 tracks the failed Xray update. The bot will retry after the compatibility change lands.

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
