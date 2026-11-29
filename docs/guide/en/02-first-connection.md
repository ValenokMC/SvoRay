# First connection

[← Contents](README.md) · [Русский](../ru/02-first-connection.md)

- [Five steps](#five-steps)
- [What you can paste](#what-you-can-paste)
- [A WireGuard or WARP file](#a-wireguard-or-warp-file)
- [Another subscription or server](#another-subscription-or-server)
- [From the clipboard or a QR code](#from-the-clipboard-or-a-qr-code)

## Five steps

<img src="../../images/en/first-run-dark.png" alt="Home at the first start: the Add connection form" width="360" align="right">

1. **Start SvoRay** from the Start menu and allow it to run as administrator.
2. **Copy the link** of the subscription your provider gave you (`https://…`), or the link of a
   single server (`vless://…`, `hysteria2://…` and so on).
3. **Paste it** into "Subscription link or profile" on Home and press **"Import"**. SvoRay
   downloads the servers and picks the first one.
4. **Pick the mode** above the form: **TUN** (all of the computer's traffic, the default) or
   **Proxy** (mostly browsers). The difference is in the [next chapter](03-connect.md).
5. **Press the big power button.** When it lights up and says "VPN is on", you are connected.
   Press it again to turn the VPN off.

At the first start the language follows Windows. To change it: **App → Language** (RU/EN), then
restart SvoRay.

<br clear="right">

## What you can paste

| What | Example | What you get |
| --- | --- | --- |
| Subscription link | `https://provider.example/sub/…` | All of the provider's servers; SvoRay refreshes them every 6 hours |
| Server link | `vless://…`, `vmess://…`, `trojan://…`, `ss://…`, `hysteria2://…`, `tuic://…` | One server in "Servers added on their own" |
| WireGuard config text | `[Interface] … [Peer] …` | A WireGuard / WARP server |

SvoRay does not accept an `http://` subscription link (no encryption): it can be read and
replaced on the way. Ask your provider for `https://`.

If a link brings no servers, SvoRay does not keep it and says so. Check the link and your
connection. Some providers need a particular User-Agent or headers; you can set them when adding
the subscription under [Subscriptions](05-subscriptions.md#adding-a-subscription).

## A WireGuard or WARP file

1. On Home, switch to the **"File .conf"** tab.
2. Press **"Choose a .conf file"** and pick the file.

WireGuard, Cloudflare WARP and WARP-style AmneziaWG configs (with `Jc`, `Jmin`, `Jmax`,
`I1`–`I5`) work. AmneziaWG configs with `H1`–`H4` or `S1`–`S4` need an AmneziaWG server, and
SvoRay does not connect those.

You cannot drag a file into the window: SvoRay runs as administrator, and Windows does not let a
file from a normal Explorer window drop into it.

## Another subscription or server

Above the server on Home there are three buttons:

| Button | What it does |
| --- | --- |
| **Update** | Downloads every subscription again |
| **Add** | Opens the form again: the new subscription or server is added next to the others |
| **Replace** | A new link instead of the selected server's subscription (say, your provider issued a new one) |

In the open server list every subscription has a bin icon to remove it with its servers; a server
added on its own has a cross.

## From the clipboard or a QR code

In **Servers**, the **"Add"** button opens a menu:

<p align="center">
  <img src="../../images/en/servers-add-dark.png" alt="Servers, the Add menu" width="380">
</p>

- **From clipboard** (or just **Ctrl+V** in the section) — adds every link on the clipboard.
- **QR code on the screen** — SvoRay finds a QR code shown on the screen (say, in Telegram).
- **QR code from an image** — a picture with a QR code.
- **Manually** — fill in a server of any protocol field by field.

Next: [Connecting: Proxy or TUN →](03-connect.md)
