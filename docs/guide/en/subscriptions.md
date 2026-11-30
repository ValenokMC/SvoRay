# Subscriptions

[← Contents](README.md) · [Русский](../ru/subscriptions.md)

- [The subscription card](#the-subscription-card)
- [Updating](#updating)
- [Adding a subscription](#adding-a-subscription)
- [Sharing](#sharing)
- [Editing and removing](#editing-and-removing)

## The subscription card

<img src="../../images/en/subscriptions-dark.png" alt="The Subscriptions section" width="360" align="right">

**Subscriptions** shows where your servers come from. Each card has:

- the name and the number of servers;
- the traffic left and the expiry date, when the provider reports them;
- when the subscription last updated and how often it updates by itself;
- the **"Automatically the fastest server"** switch, the same as the
  ["Auto (fastest)"](servers.md#auto-fastest) row on Home;
- **Update**, **Share**, **Edit** and a bin to remove it.

The traffic left on the selected server's subscription also shows on Home, under the server row.

<br clear="right">

## Updating

- SvoRay downloads every subscription again **by itself** every 6 hours. If that fails (no
  network, the provider is down), it tries again in 30 minutes.
- **Update** on a card updates one, **Update all** at the top updates every one. On Home the
  **"Update"** button above the server does the same; in the tray, "Update subscriptions".
- An update does not drop the connection when the server list and the rules stay the same.

**How to download** — the switch at the top of the section:

- **Directly** — from the provider's site, without the VPN (the default);
- **Through VPN** — through the running connection, when the provider's site is blocked for
  you. With the VPN off it still goes direct.

## Adding a subscription

1. Press **"Add subscription"**.
2. Paste the `https://…` link from your provider.
3. Press **"Add"**. SvoRay downloads the servers at once and switches to the first one.

A link that brings no servers is not kept. Some providers need a particular **User-Agent**,
**HTTP headers**, **conversion** or a **name filter**; those are under "More" in the same form.

There you can also **create a group without a link**: a folder for servers you add by hand. Move
servers into it in the Servers section (the "Move" action).

## Sharing

**Share** shows a QR code of the subscription link and a "Copy link" button. Handy for adding the
same subscription on your phone.

> A subscription link is personal. Whoever has it gets your servers and your traffic. Send it only
> to people you trust, and never post it.

## Editing and removing

**Edit** opens a side panel: name, link, automatic update and how often. With
[settings for experts](settings.md#settings-for-experts) on, it also has extra links, a
filter, User-Agent, headers, order, a proxy before and after the subscription's server, and a
note.

**The bin** removes the subscription together with all of its servers; SvoRay asks first.

Next: [Game mode →](game-mode.md)
