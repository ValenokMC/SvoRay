# Install, update and uninstall

[← Contents](README.md) · [Русский](../ru/install.md)

- [Requirements](#requirements)
- [Installing](#installing)
- [The SmartScreen warning](#the-smartscreen-warning)
- [Why administrator rights](#why-administrator-rights)
- [Updating](#updating)
- [Where the data lives](#where-the-data-lives)
- [Uninstalling](#uninstalling)

## Requirements

- Windows 10 or 11, 64-bit.
- Your own subscription or server. SvoRay has no servers of its own; it connects to what your
  provider gave you.

## Installing

1. Download the installer:
   **[SvoRay-setup.exe](https://github.com/ValenokMC/SvoRay/releases/latest/download/SvoRay-setup.exe)** —
   this link always points at the latest version. The same file with the version in its name is
   on the [Releases](https://github.com/ValenokMC/SvoRay/releases) page.
2. Run it and confirm Windows' "Do you want to allow this app to make changes" prompt.
3. If a blue SmartScreen window appears, see [below](#the-smartscreen-warning).
4. Press "Install". There is no folder to choose: SvoRay always goes into `Program Files`.
5. At the end you can start SvoRay right away. It gets a Start menu shortcut, none on the desktop.

> **Portable ZIP.** Releases also carry an archive, but SvoRay refuses to run its cores from a
> folder any program can change (such as Downloads); see
> ["Core not started"](faq.md#core-not-started-the-folder-can-be-changed-without-administrator-rights).
> Use the installer.

## The SmartScreen warning

SvoRay has no paid code-signing certificate, so Windows may say "Windows protected your PC" and
"Unknown publisher". That means the file is not signed, not that it is malware.

1. Press **"More info"**.
2. Press **"Run anyway"**.

To make sure the file is the right one, compare its SHA-256 with `SHA256SUMS.txt` from the same
release:

```powershell
Get-FileHash .\SvoRay-setup.exe -Algorithm SHA256
```

If your antivirus complains about SvoRay, see the [FAQ](faq.md#antivirus-removes-or-blocks-svoray).

## Why administrator rights

SvoRay always runs as administrator, so Windows asks for permission each time you start it by
hand. The rights are needed for:

- **TUN mode** — it creates a virtual network adapter that carries all traffic;
- **Kill Switch** — it puts filters into the Windows firewall;
- switching between Proxy and TUN without a restart.

With [Start with Windows](settings.md#start-with-windows) there is no prompt: SvoRay starts
through a scheduled task.

## Updating

SvoRay checks GitHub for new versions itself every 6 hours, at start and while it runs in the
tray. When one is out:

1. SvoRay asks "Install SvoRay X? You have Y." (with the window hidden, it shows a
   Windows notification). An update button with a dot appears at the bottom of the section menu.
2. Press **"Install"**. SvoRay downloads the installer, checks its SHA-256 checksum, turns the
   VPN off, installs the update and starts again.
3. "Later" puts the question off for a day.

**To check by hand** there are two ways:

- **the link at the bottom of Home.** It reads "Up to date" when there is nothing new, "Check for
  updates" when it has not checked for a while, or "Update to X.Y.Z" when a new version is out. A
  click checks right away (and offers to install a version it found);
- **App → Updates → SvoRay update** — the same in the settings.

The old way works too: download the new installer and run it over the current version. Settings,
subscriptions and servers are kept.

Xray and sing-box are not updated separately: they come with each SvoRay version, already tested.

## Where the data lives

Settings, subscriptions, servers and logs are in

```
%LOCALAPPDATA%\SvoRay
```

To open it: **App → Show settings for experts → Data, statistics and lists → Open the data
folder**.

> **Never send this folder to anyone.** It holds your subscription links and server keys in
> clear text. To move to another computer use a [backup](settings.md#backup).

## Uninstalling

1. **Windows Settings → Apps → Installed apps → SvoRay → Uninstall.**
2. The uninstaller asks whether to remove the settings, subscriptions and profiles. The default is
   "No": they stay for a reinstall. Press "Yes" to erase them.

Usually nothing needs fixing: when SvoRay quits it clears the system proxy itself, and Windows
removes the Kill Switch filters even after a crash. If sites do not open after uninstalling, see
["No internet after disconnecting"](faq.md#no-internet-after-disconnecting-or-closing-svoray).
