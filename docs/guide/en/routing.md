# Routing

[← Contents](README.md) · [Русский](../ru/routing.md)

- [Rules from the server](#rules-from-the-server)
- [Bypass VPN for torrents](#bypass-vpn-for-torrents)
- [Your own domain list](#your-own-domain-list)
- [The Russia preset](#the-russia-preset)
- [Saving changes](#saving-changes)
- [For experts: v2rayN rule sets](#for-experts-v2rayn-rule-sets)

Routing decides which sites and programs go through the VPN and which go direct. Open it with the
**"Routing"** row on Home or from the menu. The row on Home shows a short summary: "All traffic
via VPN", "Without VPN: 3 domains", "+ server".

<p align="center">
  <img src="../../images/en/routing-dark.png" alt="The Routing section" width="380">
</p>

## Rules from the server

If your subscription sends its own routing rules (in the Happ format, the same rules Happ and
INCY use on a phone), the **"Use the rules from the server"** switch applies them: local sites and
game services go direct, ads are blocked, the rest goes through the VPN.

Your own domain list wins over the server's rules. When the selected server's subscription sends
no rules, the switch is shown faded: your choice is kept and applies once rules arrive.

## Bypass VPN for torrents

This switch is on by default, including after an update. It only applies in TUN mode.
All traffic from known torrent clients such as qBittorrent and µTorrent goes direct,
as does recognized BitTorrent traffic from other apps. In proxy mode, clients configured
to use the local SOCKS or HTTP proxy follow the usual routing rules.

The bypass takes priority over your domain list and server rules. Peers can see your public
IP address on direct connections. To use normal routing rules, turn off **Bypass VPN for torrents**
and click **Save**.

## Your own domain list

**How to apply the list** — pick one:

- **Everything via VPN except the list** (default) — the listed domains open directly. Good for
  banks, government services and local sites that refuse foreign addresses.
- **Only the list via VPN** — only the listed domains go through the VPN, the rest goes direct.
  With an empty list the VPN is not used at all.

**To add a domain:**

1. Type it into the field, for example `example.com`. Subdomains (`www.example.com`,
   `api.example.com`) are covered automatically.
2. Press **Enter** or **"Add"**.

You can paste many domains at once: one per line, or separated by spaces, commas or semicolons.
The cross next to a domain removes it.

DNS for these domains takes the same path as their traffic. Otherwise a site opened directly
would get an address "from the wrong country".

## The Russia preset

**"Russia preset"** adds services that often refuse foreign addresses: Gosuslugi, banks, Yandex,
VK, marketplaces and their CDNs. SvoRay downloads the current list first and falls back to the
built-in one.

The preset makes sense with "Everything via VPN except the list".

## Saving changes

Changes here do not apply at once: a **"You have unsaved changes"** bar with **"Discard"** and
**"Save"** appears at the bottom of the window. After saving, with the VPN on, SvoRay reconnects
with the new rules.

Network, Bypassing blocks and App work the same way.

## For experts: v2rayN rule sets

With **App → "Show settings for experts"** on, a **"v2rayN rule sets"** group appears at the
bottom: the domain strategy for Xray and sing-box, the list of sets, importing the built-in sets,
a rule editor.

SvoRay builds the **"SvoRay"** set itself from the settings above and turns it on again at every
connect, routing save and game mode switch. You can view and copy it; edit a copy.

Next: [Network and Bypassing blocks →](network-bypass.md)
