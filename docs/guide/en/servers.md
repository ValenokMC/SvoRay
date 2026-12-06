# Servers and ping

[← Contents](README.md) · [Русский](../ru/servers.md)

- [Picking a server on Home](#picking-a-server-on-home)
- [The Servers section](#the-servers-section)
- [Ping all](#ping-all)
- [Server actions](#server-actions)
- [Auto (fastest)](#auto-fastest)

## Picking a server on Home

<img src="../../images/en/server-list-dark.png" alt="The open server list on Home" width="360" align="right">

Click the "Server" row to open the list. Servers are grouped by subscription; each group heading
shows its name and the number of servers. Servers added one by one are under "Servers added on
their own". The last row, "Add a subscription or file…", opens the add form.

A flag in a server's name is drawn as a picture. Servers without a flag get a coloured tile:

- orange with a shield — WireGuard and Cloudflare WARP;
- blue with a handset — [FreeTurn](freeturn.md);
- grey-teal with a server — everything else.

You can pick another server while the VPN is on; SvoRay switches by itself.

<br clear="right">

## The Servers section

<img src="../../images/en/servers-dark.png" alt="The Servers section with delays" width="360" align="right">

The full list of every server: flag, name, protocol and transport, subscription, delay.

- **Tabs** above the list: "All", each subscription and "Servers added on their own".
- **Search** by name or address.
- The active server has a check mark and a bar on the left.
- The delay is coloured: green is fast, yellow is fair, red "no answer" means the server did not
  respond.

The **"Add"** button is here too: [from the clipboard, a QR code or by hand](first-connection.md#from-the-clipboard-or-a-qr-code).

<br clear="right">

## Ping all

**"Ping all"** measures the real delay of every server in the current tab. **Esc** stops it. The
"⋮" menu next to it does more:

- delay and speed of all servers;
- sort by the test result;
- remove the servers that failed the check (SvoRay asks first).

## Server actions

The "⋯" button on a server row (or a right click):

| Action | What it does |
| --- | --- |
| Make active | Use this server for the connection |
| Ping and speed | Test one server: tcping, real delay, UDP, speed |
| Share (QR code) | A QR code and the link, for a phone or another computer |
| Copy link | The server's link to the clipboard |
| Edit | Every field of the server in a side panel |
| Clone, Move, Delete | As named; deleting asks first |

Several servers can be selected (Ctrl or Shift + click) to apply an action to all of them.

> A server link holds everything needed to connect. Share it only with people you trust.

## Auto (fastest)

The server list on Home has an **"Auto (fastest)"** row for every subscription with more than one
server. Pick it, and SvoRay measures the ping of that subscription's servers (a few seconds after
connecting, then every 15 minutes) and moves to one that is clearly faster. The line under the server shows which one is in use: "In use: Germany · 48 ms".

- The same switch, **"Automatically the fastest server"**, is on the subscription's card in
  [Subscriptions](subscriptions.md).
- While the VPN is on, SvoRay checks once a minute that the server in use answers. When it misses
  twice in a row, SvoRay measures the whole subscription at once and moves to a server that
  answers, usually within two or three minutes of the failure ("No answer; moved to …").
  When the core's log shows many connections through the server failing at once, the check runs
  right away instead of at its next minute, so the move (or, without auto, the "No response from
  the server" notice) comes sooner. With sing-box this works at the default log level; Xray
  reports most failures only at the "info" level.
- The VPN core also keeps a few servers of the subscription in reserve and checks them every
  30 seconds (every 2 minutes on a metered connection), through each server. When the server in
  use stops answering, new connections go through a reserve server at once, without
  reconnecting. The line under the server then says so ("In use: Netherlands (Germany does not
  answer)"), and SvoRay makes that server its choice ("Germany does not answer; now
  Netherlands"). The kill switch lets the core reach these reserve servers and no others. This
  is not done for WireGuard, FreeTurn, WARP and chains.
- While a game from [game mode](game-mode.md) is running, SvoRay does not switch servers for
  speed, so a match is not cut off.
- Picking a particular server by hand turns auto off for that subscription, with the notice
  "Auto choice off: server picked by hand".

Next: [Subscriptions →](subscriptions.md)
