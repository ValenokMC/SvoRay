# SvoRay — Project Status

Last updated: 2026-12-12. Also check live GitHub PRs/issues and `CHANGELOG.md` (`## Unreleased`).

## Current state

- **Latest local commit on `main`:** `0f153df` (2026-12-11, `docs: multi-model agent instructions (AGENTS.md, STATUS.md) (#153)`).
- **Releases shipped:** `0.8.0` (05.12), `0.8.1`–`0.8.2` (06.12), `0.8.3`–`0.8.5` (07.12), `0.8.6` (08.12, core update bot).
  - Highlights in `0.8.0`–`0.8.5`: full audit P0/most P1 fixes, safe subscription parsing, Kill Switch improvements + expert `SSH to VPN server` toggle (`0.8.5`), core liveness & multi-standby failover, game folder display, icon-only navigation rail (`0.8.4`), FreeTurn 5.1 VK web sign-in, automatic 7-day delayed self-update, routing list off-mode.
- **GitHub automation:** `core-update.yml`, `release.yml`, `ci.yml`, and clean replays in `upstream-sync.yml` run fully autonomously without AI. Claude Code conflict resolution has been removed from `upstream-sync.yml`; conflicts now open a manual-merge issue with `upstream.patch` attached and `.github/prompts/upstream-merge.md` as the local merge guide.
- **Open GitHub PR:** PR #151 (`bot/release-sync-0.8.6` — `Bring SvoRay 0.8.6's core pins and notes from release`, opened 2026-12-08) is awaiting review/merge on GitHub.

## Where work stopped

- **Live acceptance checks for `0.8.1`–`0.8.5`:** The owner opted to ship without full live checks on 06–07.12 (`0.8.5` SSH toggle was verified separately for server backup access; remaining scenarios from the `0.8.1`–`0.8.4` audit checklist are still with the owner).
- **Local untracked plans (`docs/plans/`, intentionally not in git):** contain the 57-finding December 2026 audit (`docs/plans/audit-2026-12/00-summary.md`) and future ideas (`android-port.md`, `live-test-0.7.0.md`).

## Next steps & open items

1. Check GitHub PR #151 (`bot/release-sync-0.8.6`) and any open workflow runs/issues; pull latest `main`.
2. Pending audit items awaiting owner implementation/decision:
   - Captive portal sign-in flow and IPv6/hotspot/VM edge cases (audit PR4 / PR9).
   - Strict persistent Kill Switch mode with emergency tray exit.
   - Update package signing (minisign) and 3-hour release hold timer (audit PR11).
   - Data folder `%LOCALAPPDATA%\SvoRay` ACL hardening, PerMonitorV2, HTTP Range resume.
   - Update guide screenshots in `docs/images/` (currently predate icon-only rail).

## Open questions

- Confirm whether PR #151 (`0.8.6` core sync) should be merged and whether live checks on `0.8.1`–`0.8.5` surfaced any issues on mobile hotspots or hotels.
