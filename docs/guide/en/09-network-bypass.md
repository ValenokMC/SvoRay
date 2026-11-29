# Network and Bypassing blocks

[← Contents](README.md) · [Русский](../ru/09-network-bypass.md)

These sections are for people who know why they need a proxy port or TLS fragmentation. An
ordinary connection does not need them: SvoRay sets everything it needs to work by itself.

- [Network](#network)
- [Bypassing blocks](#bypassing-blocks)
- ["Set by SvoRay"](#set-by-svoray)

## Network

<img src="../../images/en/network-dark.png" alt="The Network section" width="360" align="right">

At the top are links to the groups: Proxy, Local network, Kill Switch, DNS (for experts also
TUN, Inbound and Core).

- **Proxy mode.** "Mixed Port" is HTTP and SOCKS on one port; SvoRay also keeps the next seven
  ports for itself. "Exceptions" are addresses that skip the system proxy, separated by `;`, for
  example `localhost;192.168.*`.
- **Access from the local network.** "Allow connections from the LAN" lets other devices at home
  use this computer's proxy. "Separate port with a login" gives the network its own port (the
  main one + 2); fill in both the user and the password, or the port stays open without a login.
- **Kill Switch** — the same switch as on Home. See the [Kill Switch chapter](07-kill-switch.md).
- **DNS** — your own hosts entries, DNS for direct connections; for experts, strategies, FakeIP
  and your own DNS in the Xray or sing-box format.
- **TUN mode** (for experts) — SvoRay sets up the adapter itself on every connect; what it sets is
  shown read-only.

<br clear="right">

## Bypassing blocks

<img src="../../images/en/bypass-dark.png" alt="The Bypassing blocks section" width="360" align="right">

If your provider gets in the way of connecting to the server:

- **Fragmentation → "Split the TLS handshake".** The first packets of a connection go out in
  pieces, so the provider's filter cannot read the site's name. The start of a connection may get
  a little slower. Piece length and interval are under "More: fragmentation" for experts.
- **Disguise → "Default TLS fingerprint".** Which browser the TLS handshake looks like, for servers
  that do not set one. "Default" is v2rayN's default.
- **FreeTurn** — connecting through VK calls when the operator lets only whitelisted sites
  through. See the [FreeTurn chapter](10-freeturn.md).
- For experts: **Transport** — Mux and the line speed for Hysteria; User-Agent.

<br clear="right">

## "Set by SvoRay"

Some fields show a lock and **"set by SvoRay"**: the DNS servers, the TUN stack and MTU, the
routes. SvoRay sets them on every connect, or routing, game mode or the Kill Switch would break,
so they cannot be changed here.

Only the fields you changed are saved, with **"Save"** in the bar at the bottom of the window.

Next: [FreeTurn →](10-freeturn.md)
