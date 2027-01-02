# Troubleshooting and FAQ

[← Contents](README.md) · [Русский](../ru/faq.md)

**Troubleshooting**

- [No internet after disconnecting or closing SvoRay](#no-internet-after-disconnecting-or-closing-svoray)
- ["Core not started": the folder can be changed without administrator rights](#core-not-started-the-folder-can-be-changed-without-administrator-rights)
- [Antivirus removes or blocks SvoRay](#antivirus-removes-or-blocks-svoray)
- [Windows SmartScreen will not run the installer](#windows-smartscreen-will-not-run-the-installer)
- [The server does not answer, or "Connection error"](#the-server-does-not-answer-or-connection-error)
- [A bank, Gosuslugi or another Russian site does not open](#a-bank-gosuslugi-or-another-russian-site-does-not-open)
- [A game or Discord does not go the way it should](#a-game-or-discord-does-not-go-the-way-it-should)
- [FreeTurn asks you to sign in to VK](#freeturn-asks-you-to-sign-in-to-vk)
- [The window is gone](#the-window-is-gone)

**Questions**

- [Does SvoRay come with servers?](#does-svoray-come-with-servers)
- [Does SvoRay make me anonymous?](#does-svoray-make-me-anonymous)
- [Can I use it alongside v2rayN or another VPN?](#can-i-use-it-alongside-v2rayn-or-another-vpn)
- [How do I move SvoRay to another computer?](#how-do-i-move-svoray-to-another-computer)
- [Is there a phone or macOS version?](#is-there-a-phone-or-macos-version)

---

## No internet after disconnecting or closing SvoRay

Check in this order:

1. **SvoRay still thinks the VPN should be on.** With the [Kill Switch](kill-switch.md) on, the
   internet is closed until the VPN connects. Open SvoRay and press the power button to turn the
   VPN off, or turn the Kill Switch off.
2. **SvoRay crashed in Proxy mode.** On a normal exit SvoRay removes the system proxy itself; after
   a crash it may stay behind. Start SvoRay and quit through the tray → "Exit". Or by hand:
   **Windows Settings → Network & internet → Proxy → Manual proxy setup** — turn off "Use a proxy
   server".
3. **Another VPN client is on.** Two clients in TUN mode get in each other's way. Turn the other
   one off.

Windows removes the Kill Switch filters itself whenever SvoRay is not running, even after a crash.

## "Core not started": the folder can be changed without administrator rights

The full message starts with "SvoRay did not start …: … can be changed without administrator
rights…".

SvoRay runs as administrator and starts the Xray and sing-box cores with those rights too. If any
program can replace the core's files, that is a security hole, so SvoRay refuses to run them.

**Fix:** install SvoRay with the [installer](install.md#installing). It puts the program into
`Program Files` and locks the folder. This usually happens with the portable ZIP unpacked into
Downloads or onto the desktop.

## Antivirus removes or blocks SvoRay

Antiviruses sometimes flag VPN tools (Xray, sing-box) as suspicious; it is a false positive common
for such programs. What to do:

1. Download SvoRay only from the [Releases](https://github.com/ValenokMC/SvoRay/releases) page.
2. Compare the file's SHA-256 with `SHA256SUMS.txt` from the same release (the command is in the
   [install chapter](install.md#the-smartscreen-warning)).
3. If it matches, add `C:\Program Files\SvoRay` to the antivirus exceptions and reinstall SvoRay
   over the top.
4. Report the false positive to the antivirus vendor; that helps everyone.

The source code is open: you can check what the program does and build it yourself.

## Windows SmartScreen will not run the installer

Press **"More info" → "Run anyway"**. The warning shows because SvoRay has no paid code-signing
certificate. Details are in the [install chapter](install.md#the-smartscreen-warning).

## The server does not answer, or "Connection error"

**Windows TUN driver stuck.** Restart your PC. If **Reset driver** appears, you can try it
once before restarting. SvoRay checks for other active Wintun adapters, removes the stopped
driver service and retries the connection. If the error returns or the button is missing,
restart Windows.

1. Press **"Ping"** on the server. "No response": pick another server.
2. Update the subscription (**"Update"** on Home): the provider may have changed its servers.
3. The reason is under the "Connection error" title. Details are in the [Log](log-support.md#log).
4. If your provider gets in the way, try **Bypassing blocks → "Split the TLS handshake"**.
5. If only the operator's whitelisted sites work, you need [FreeTurn](freeturn.md).
6. If nothing helps, write to your subscription provider: SvoRay cannot see what happens on its
   servers.

## A bank, Gosuslugi or another Russian site does not open

Many Russian services refuse foreign addresses. Open [Routing](routing.md), choose "Everything
via VPN except the list" and press **"Russia preset"**, or add the site's domain yourself. Then
**"Save"**.

## A game or Discord does not go the way it should

- **Discord or a game does not work in Proxy mode** — they do not use the system proxy. Switch to
  **TUN**.
- **A game goes through the VPN but should go direct** — turn on [game mode](game-mode.md) (in
  TUN). If the game is not under "Found automatically", add its folder.
- **A game has no internet with the Kill Switch on** in Proxy mode — that is expected; see
  [Kill Switch and Proxy mode](kill-switch.md#kill-switch-and-proxy-mode).

## FreeTurn asks you to sign in to VK

Since version 5 the FreeTurn client joins the call from your VK account. SvoRay opens a "Sign in to
VK" window by itself; sign in there and the window closes. If SvoRay is in the tray, click the
notification or **"Sign in to VK"** on Home. A VK WorkSpace guest link needs no sign-in. See the
[FreeTurn chapter](freeturn.md#sign-in-to-vk).

## The window is gone

The cross hides SvoRay in the tray; the VPN keeps working. Click SvoRay's icon by the clock (it
may be under the "^" arrow). To quit, right-click → "Exit".

---

## Does SvoRay come with servers?

No. SvoRay is a client for your subscription or server. It does not sell or hand out access to
servers.

## Does SvoRay make me anonymous?

No. SvoRay sends your traffic through the server you picked, nothing more. It does not provide
anonymity; how far the server can be trusted depends on its owner.

## Can I use it alongside v2rayN or another VPN?

You can have both installed, but do not keep TUN on in two clients at once. Turn the VPN off in
one before turning it on in the other.

## How do I move SvoRay to another computer?

**App → Backup → "Backup to local"**, move the ZIP, install SvoRay on the new computer and press
**"Restore from local"**. See [Backup](settings.md#backup).

## Is there a phone or macOS version?

No, Windows 10 and 11 only. On a phone, open the same subscription in any compatible client;
**Subscriptions → Share** shows a QR code.
