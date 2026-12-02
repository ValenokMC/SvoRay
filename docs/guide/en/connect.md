# Connecting: Proxy or TUN

[← Contents](README.md) · [Русский](../ru/connect.md)

- [The power button](#the-power-button)
- [Proxy or TUN](#proxy-or-tun)
- [Checking that the VPN works](#checking-that-the-vpn-works)
- [The tray icon](#the-tray-icon)
- [Closing the window and quitting](#closing-the-window-and-quitting)

## The power button

<img src="../../images/en/home-dark.png" alt="Home: VPN is on" width="360" align="right">

The big round button on Home turns the VPN on and off.

| How it looks | What it means |
| --- | --- |
| Grey ring, "VPN is off" | Disconnected |
| Yellow, "Connecting…" | The core is starting |
| Glows in the accent colour, "VPN is on" | Traffic goes through the server |
| Red, "Connection error" | Could not connect; the reason is under the title |

The line under the title says what goes through the VPN: "All computer traffic is routed through
the VPN" in TUN, "Applications that use the system proxy are routed through the VPN" in Proxy.
"· games connect directly" means [game mode](game-mode.md) is on.

<br clear="right">

## Proxy or TUN

The switch under the button. Each mode has an "i" with a tooltip.

| | **TUN** (default) | **Proxy** |
| --- | --- | --- |
| What goes through the VPN | All of the computer's traffic: browsers, games, Discord, messengers | Programs that use the Windows system proxy, mostly browsers |
| How | A virtual network adapter | The Windows system proxy |
| Game mode | Works | Not needed: games go direct anyway |
| When to choose it | Almost always | When you want the VPN in the browser only |

You can switch modes while the VPN is on; SvoRay reconnects by itself. Do not keep TUN on in
SvoRay and in another VPN client (official v2rayN included) at the same time.

When the computer moves to another network (another Wi-Fi, a phone's hotspot), SvoRay reconnects
TUN by itself within a few seconds. If the internet does not come back, turn the VPN off and on.

## Checking that the VPN works

On the right of the server row is the **"Ping"** button. It answers two different questions:

- **VPN off** — measures the delay to the selected server, through the protocol itself rather
  than a plain TCP connection. A green number is fast, yellow is fair, red "No response" means
  the server does not answer.
- **VPN on** — checks that traffic really leaves through the server and shows the exit country:
  "VPN is working. Internet exit: … Delay: … ms".

If it says "Traffic is not passing through the VPN", pick another server or update the
subscription.

## The tray icon

SvoRay's icon by the clock changes shape, not only colour:

| Icon | State |
| --- | --- |
| Thin grey ring | Off |
| Yellow arc | Connecting |
| Thick ring in the accent colour | On |
| Ring with a centre dot | On, game mode |
| Red circle with "!" | Error |

A left click opens the window. A right click opens the menu: turn the VPN on or off, pick a
server, update subscriptions, open the window, exit.

## Closing the window and quitting

The cross in the title bar **hides the window in the tray**; the VPN keeps working. To quit,
right-click the tray icon and choose **"Exit"**. On exit SvoRay turns the VPN off and removes the
system proxy and the Kill Switch filters, so the internet works as it would without SvoRay.

Next: [Servers and ping →](servers.md)
