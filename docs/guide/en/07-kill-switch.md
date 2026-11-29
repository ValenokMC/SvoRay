# Kill Switch

[← Contents](README.md) · [Русский](../ru/07-kill-switch.md)

- [What it does](#what-it-does)
- [What stays reachable](#what-stays-reachable)
- [Getting the normal internet back](#getting-the-normal-internet-back)
- [Kill Switch and Proxy mode](#kill-switch-and-proxy-mode)

## What it does

While the VPN is on, the internet works **only through it**. Nothing goes out directly while it
connects or after the link to the server drops: if the VPN falls over, sites simply stop opening,
and your real address stays hidden.

Turn it on with the **"Kill Switch"** switch on Home (the same switch is in **Network**). It
takes effect at once.

The line under the power button may then say "Kill Switch blocks the internet until the VPN
connects": the protection is working, and the VPN is not up yet.

## What stays reachable

- **The local network**: the router, a printer, a NAS, other computers at home.
- The VPN itself: the Xray and sing-box cores, SvoRay and its updates.
- The "skip the VPN" routes you picked: [game mode](06-game-mode.md), your
  [domain list](08-routing.md), the server's rules.

DNS queries to the router are blocked: the router would forward them to your provider, which
would then see every site you open.

## Getting the normal internet back

The Kill Switch acts **only while you want the VPN on**. Any of these brings the normal internet
back at once:

1. Press the **power button**: the VPN turns off and the block is lifted.
2. Or turn the **"Kill Switch"** switch off.
3. Or quit SvoRay (tray → "Exit").

The Kill Switch filters live exactly as long as SvoRay runs: when it closes, crashes or updates,
Windows removes them itself. You cannot be left without internet "for good" because of the Kill
Switch. If there is no internet with SvoRay closed, the cause is something else; see the
[FAQ](13-faq.md#no-internet-after-disconnecting-or-closing-svoray).

## Kill Switch and Proxy mode

The Kill Switch works in both modes. But in **Proxy** mode only programs that use the system
proxy go through the VPN, and the rest (many games, Discord, some messengers) are left **without
internet** while the Kill Switch is on. If they need the internet, choose TUN.

Next: [Routing →](08-routing.md)
