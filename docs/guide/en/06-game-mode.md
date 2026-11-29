# Game mode

[← Contents](README.md) · [Русский](../ru/06-game-mode.md)

- [What it does](#what-it-does)
- [Turning it on](#turning-it-on)
- [Which games were found](#which-games-were-found)
- [Adding your own game folder](#adding-your-own-game-folder)

## What it does

Games and game launchers connect **directly**, with their normal ping, while everything else —
the browser, Discord, messengers — still goes **through the VPN**. Useful when you need the VPN
for Discord but the game server is closer without it.

Game mode works in **TUN** mode. In Proxy mode it is not needed: games bypass the system proxy
anyway.

## Turning it on

Use the **"Game mode"** switch on Home. You can switch it while the VPN is on.

While it is on:

- "· games connect directly" appears under the power button;
- the tray icon is a ring with a centre dot.

## Which games were found

<img src="../../images/en/routing-games-dark.png" alt="Routing, the Game mode group: your folders and the games found" width="360" align="right">

SvoRay finds games and launchers by itself: Steam, Epic Games, Battle.net, EA app, Riot, Ubisoft
Connect, GOG, Lesta (Mir Tankov), HoYoPlay, Xbox, Roblox and more, and anti-cheat services (Easy
Anti-Cheat, BattlEye).

To see exactly what was found: **Routing → Game mode → "Found automatically"**. Each row says what
reported it: a launcher, a library ("Every game in this folder"), a single game or an anti-cheat.
The full path is in a tooltip.

The list is refreshed each time you open the section. It is the same search SvoRay runs on
connect, so exactly these folders skip the VPN.

<br clear="right">

## Adding your own game folder

If a game is not under "Found automatically":

1. **Routing → Game mode → "Add a game folder"**.
2. Pick the **game's own** folder (say, `D:\Games\My game`).
3. Press **"Save"** in the bar at the bottom of the window.

SvoRay refuses a folder that is too broad — a drive root, Windows, Program Files or a whole user
profile — since then every program would skip the VPN. SvoRay's own folder cannot be added
either.

Next: [Kill Switch →](07-kill-switch.md)
