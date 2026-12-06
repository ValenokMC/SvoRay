# SvoRay guide

[Русский](../ru/README.md) · **English** · [← Back to the project page](../../../README.md)

SvoRay is a VPN client for Windows: paste your own subscription, pick a server and press one
button. This guide covers the version with one window and a section menu on the left (0.7 and
later).

<p align="center">
  <img src="../../images/en/home-dark.png" alt="SvoRay Home: VPN on, TUN mode, a server selected" width="380">
</p>

## Getting started

1. [Install, update and uninstall](install.md)
2. [First connection](first-connection.md) — add a subscription or a server
3. [Connecting: Proxy or TUN](connect.md)

## Every day

4. [Servers and ping](servers.md) — pick a server, check the delay, "Auto (fastest)"
5. [Subscriptions](subscriptions.md) — update, share, remove
6. [Game mode](game-mode.md) — games without the VPN, the games found
7. [Kill Switch](kill-switch.md) — what it blocks and how to get the normal internet back
8. [Routing](routing.md) — which sites skip the VPN, the Russia preset

## When you need more

9. [Network and Bypassing blocks](network-bypass.md) — for experts
10. [FreeTurn](freeturn.md) — connecting through VK calls under whitelists
11. [App settings](settings.md) — theme, language, autostart, backup
12. [Log and support](log-support.md)
13. [Troubleshooting and FAQ](faq.md)

## The sections of the window

The menu is the strip on the left. Every section is an icon with a short name under it, always
in view, and Home is at the top. Hover an icon to see the section's full name.

<p align="center">
  <img src="../../images/en/menu-dark.png" alt="SvoRay's section menu" width="380">
</p>

| Section | What is there |
| --- | --- |
| **Home** | The power button, Proxy/TUN, the server, game mode, Kill Switch, routing |
| **Servers** | Every server, ping, adding by hand, from the clipboard or a QR code |
| **Subscriptions** | A card per subscription: update, traffic left and expiry, Share, Edit |
| **Routing** | The server's rules, your domain list, the Russia preset, game folders |
| **Network** | Proxy port, access from the local network, TUN, Kill Switch, DNS |
| **Bypassing blocks** | Fragmentation and the TLS fingerprint, FreeTurn |
| **App** | Theme, accent colour, font size, language, startup, updates, backup |
| **Log** | What the core writes: the connection, errors |
| **Support** | Contacting support, the version, the projects SvoRay is built on |
| **Classic v2rayN** | The full v2rayN interface, for what SvoRay's sections do not have yet |

The bottom of the strip shows the connection state as a dot (hover it for the text). When a new
version is out, an update button with a dot appears there too. The version is on the Support
section.

## Words used in this guide

- **Subscription** — an `https://…` link from your VPN provider. SvoRay downloads the server list
  from it and keeps it up to date.
- **Server** (profile) — one connection: from a subscription or added on its own (`vless://`,
  `hysteria2://`, a WireGuard config and so on).
- **Core** — the program that actually carries the traffic: Xray or sing-box. SvoRay ships them
  itself, in tested versions.
- **TUN** — the mode in which all of the computer's traffic goes through the VPN, not only the
  browser.
