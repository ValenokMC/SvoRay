# App settings

[← Contents](README.md) · [Русский](../ru/settings.md)

The **App** section in the menu.

- [Appearance](#appearance)
- [Language](#language)
- [Start with Windows](#start-with-windows)
- [Updates](#updates)
- [Backup](#backup)
- [Settings for experts](#settings-for-experts)
- [Classic v2rayN](#classic-v2rayn)

<p align="center">
  <img src="../../images/en/app-dark.png" alt="The App section, dark theme" width="330">
  <img src="../../images/en/app-light.png" alt="The App section, light theme" width="330">
</p>

## Appearance

- **Theme** — "As in Windows" (the default: light or dark along with Windows), "Dark" or "Light".
- **Accent colour** — the colour of the power button, switches and highlights. "Default" is mint.
- **Font size** — 10 to 16; "Default" is the standard size.

Theme, colour and size apply at once, without a restart, to the whole window, the tray menu and
the dialogs.

## Language

Russian or English: the **RU / EN** switch. The language changes after SvoRay restarts.

## Start with Windows

- **Start with Windows** — when you sign in to Windows, SvoRay starts in the tray **without a UAC
  prompt** and connects to the selected server.
- **Start hidden in the tray** — the window does not open at start; SvoRay waits in the tray.

## Updates

- **SvoRay update** — the button shows what is known about new versions: **"Check for updates"**
  (a click checks now; "Checking…" while it does), **"Up to date"** (you have the newest) or
  **"Update to X.Y.Z"** (a click installs it; "Downloading… N%" meanwhile). SvoRay checks by itself
  every 6 hours anyway; the link at the bottom of Home does the same. How an update goes is in the [install chapter](install.md#updating).
- **Update geo files every, hours** — 0 means "never". The data SvoRay needs comes with each of
  its releases, so this can usually stay as it is.
- How often subscriptions update is set per subscription in
  [Subscriptions](subscriptions.md#editing-and-removing).

## Backup

Settings, servers and subscriptions in one ZIP file.

- **Backup to local** — make a copy.
- **Restore from local** — SvoRay saves a copy of the current settings and restarts with the
  restored ones.

> The copy holds your subscription links and server keys. Keep it like a password.

For experts there is a backup to **WebDAV** (address, user, password, folder).

## Settings for experts

The **"Show settings for experts"** switch at the top of the section adds "More" groups and rare
settings to every page. In App these are:

- the font, hardware acceleration, restarting as administrator;
- geo file and rule sources, downloading through the VPN, pre-release versions;
- backup to WebDAV;
- **hotkeys**: show or hide the window, turn the VPN on or off, switch Proxy / TUN;
- server test addresses, the timeout, how many tests run at once;
- the data folder, traffic statistics, how many servers the tray menu shows;
- the core for each protocol and full Xray and sing-box config templates.

> A full config template replaces the config SvoRay builds: SvoRay's routing (the Russia preset,
> game mode, the subscription's rules) and its DNS stop working while it is on.

## Classic v2rayN

At the bottom of the menu is **"Classic v2rayN"**: the full v2rayN interface SvoRay is built on,
with everything SvoRay's sections do not have yet. To come back: **"Back to SvoRay"** or any
section in the menu.

Next: [Log and support →](log-support.md)
