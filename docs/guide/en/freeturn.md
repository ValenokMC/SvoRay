# FreeTurn

[← Contents](README.md) · [Русский](../ru/freeturn.md)

FreeTurn is in SvoRay from version 0.7 on: **Bypassing blocks → FreeTurn**. Its "Detailed guide"
button leads to this page.

- [What it is](#what-it-is)
- [When it helps and when it does not](#when-it-helps-and-when-it-does-not)
- [What you need](#what-you-need)
- [Step by step](#step-by-step)
- [Connection state](#connection-state)
- [Sign-in to VK](#sign-in-to-vk)
- [Client ID](#client-id)
- [Settings for experts](#settings-for-experts)
- [If something goes wrong](#if-something-goes-wrong)
- [Your own FreeTurn server](#your-own-freeturn-server)

## What it is

FreeTurn carries your VPN connection **inside a VK call**. VK calls go through VK's relays (TURN
servers); with the call link FreeTurn gets temporary access to such a relay and sends your traffic
through it to a FreeTurn server, disguised as an ordinary voice stream.

In SvoRay it is one more server: WireGuard, with a blue tile and a handset. SvoRay starts the
FreeTurn client when you connect to that server and stops it when you disconnect. The client's own
traffic to VK goes around the tunnel, so there is no loop. If the call drops, WireGuard simply
falls silent; with the [Kill Switch](kill-switch.md) nothing leaks.

## When it helps and when it does not

**It helps** when the mobile operator switches on **whitelists**: only allowed sites and services
open, ordinary VPN servers do not connect, but VK calls still work.

**You do not need it** when ordinary servers connect: FreeTurn is noticeably slower, since VK
calls are limited in speed. It cannot help if VK calls do not work either.

## What you need

1. **A FreeTurn link**, `freeturn://…`. It comes from the **owner of a FreeTurn server**: you, if
   you [run your own](#your-own-freeturn-server), or someone you trust. SvoRay has no servers of its
   own. The link holds the server's address, keys and WireGuard settings.
2. **A VK call link.** You create it yourself: start a call in the VK app or on the VK site and copy
   the link to it. The call must stay on as long as you use FreeTurn.
3. **Your VK account.** With FreeTurn client 5, FreeTurn joins the call from your own
   VK account: you [sign in to VK](#sign-in-to-vk) once in SvoRay's window. A **VK WorkSpace guest
   link** (`https://calls.myteam.mail.ru/join/…`) works instead of a VK call link and needs no
   account.

## Step by step

<img src="../../images/en/bypass-dark.png" alt="Bypassing blocks, the FreeTurn group: an empty FreeTurn link field" width="360" align="right">

1. Open **Bypassing blocks → FreeTurn**.
2. Paste the FreeTurn link into **"FreeTurn link"** and press **"Add"**. A connection appears,
   named as in the link ("FreeTurn" when the link has no name).
3. Start a call in VK and **do not end it**.
4. Copy the call link, paste it into **"VK call link"** and press **"Save"**.
5. Press **"Sign in to VK"** and sign in to your account (see [Sign-in to VK](#sign-in-to-vk)).
   Not needed for a VK WorkSpace guest link.
6. If the link carries a Client ID, send it to the server owner (see [Client ID](#client-id)).
7. On Home, pick that server (the blue tile with a handset) and press the power button.

If there is no call link yet when you connect, SvoRay opens the FreeTurn section by itself and asks
for one. Sharing a FreeTurn connection never includes your call: "Share" gives the `freeturn://`
link without your private call link.

<br clear="right">

## Connection state

The status box in the FreeTurn section:

| Text | Meaning |
| --- | --- |
| Not running: it starts when you connect to this server | Ready; the VPN is off or another server is selected |
| Getting access to the VK relay… | The client is joining the call |
| Sign in to VK: FreeTurn joins the call from your VK account | [Sign in to VK](#sign-in-to-vk) |
| Connected through the VK relay | Working |
| The FreeTurn client stopped; starting it again… | The client fell over; SvoRay restarts it after a pause |
| The FreeTurn client kept failing and stopped trying… | SvoRay stopped trying: check the call and connect again |

## Sign-in to VK

Since version 5 the FreeTurn client no longer joins a VK call anonymously, and VK no longer asks it
for a captcha: it joins **from your VK account**. SvoRay asks you to sign in once:

1. Press **"Sign in to VK"** in the FreeTurn section, or on Home when it says "FreeTurn: sign in to
   VK to connect through the call". When SvoRay is on screen and a FreeTurn connection waits for the
   sign-in, the window opens by itself; from the tray, click the "Sign in to VK" notification.
2. In the **"Sign in to VK"** window, sign in to your account on VK's own page (password, code or
   QR code, as VK asks). The window closes by itself once you are in ("Signed in to VK: FreeTurn is
   connecting"); if it does not, press **"Done"**.

The window is SvoRay's own (WebView2, built into Windows 11), shows only VK's pages and keeps
nothing itself: links to other sites open in your browser. Only VK sees your password and codes.
SvoRay keeps just the VK session (the cookies VK gave), in its data folder on this computer, and
hands the FreeTurn client the path to that file, never the cookies themselves.

When VK ends the session (you signed out of VK everywhere, or it expired), FreeTurn stops asking
VK and SvoRay asks you to sign in again. **"Sign out of VK"** in the FreeTurn section deletes the
saved session; a FreeTurn connection that is up keeps going until it reconnects.

If the VK page does not load while you are connected through FreeTurn (FreeTurn cannot work
without the sign-in, so the tunnel is idle), turn the VPN off or pick another server, sign in, and
connect again. With the "RU" routing set VK goes direct and the page loads anyway.

Without the **WebView2** component SvoRay cannot sign you in: install the Microsoft Edge WebView2
Runtime from Microsoft's site. A VK WorkSpace guest link needs no sign-in.

## Client ID

A FreeTurn server lets in only the users it knows, and tells them apart by a **Client ID**. It is
written in the FreeTurn link, and SvoRay shows it in the status box once the connection is added:
"Client ID: … The server owner adds it to the allowed list".

- If the server is yours, add this Client ID to the server's allowed list.
- If it is someone else's, send the Client ID to its owner.

Treat the Client ID as personal: keep it out of public issues, chats and screenshots.

## Settings for experts

With **App → "Show settings for experts"** on, the FreeTurn section shows a **"More: FreeTurn"**
group. It applies to every FreeTurn connection; **0** or "not set" means "as in the link". Saving
reconnects a running FreeTurn connection.

| Setting | What it changes |
| --- | --- |
| **Streams** | How many parallel streams go through the VK relay, 1 to 64 (the client takes 12 by default). More is faster and steadier, but means more requests to VK from your account |
| **Streams per VK login** | How many streams share one set of VK relay credentials, 1 to 64. Fewer means more requests to VK from your account |
| **Transport to the VK relay** | TCP or UDP (TCP by default). If TCP is slow, try UDP; if UDP does not connect, use TCP |

## If something goes wrong

| What you see | What to do |
| --- | --- |
| The connection dropped | The call ended. Start a new one, paste its link, press "Save" |
| "Sign in to VK" | The sign-in expired or VK turned it down: sign in again ("Sign in to VK" on Home) |
| The VK sign-in page does not load | Turn the VPN off or pick another server, sign in, then connect again |
| It is slow | Expected: call speed is limited. Try more streams or UDP |
| It does not connect at all | Check that the call is going and that the server owner allowed your Client ID |
| "Enter the VK call link" | Paste the call link and press "Save" |
| "A link like https://… is needed" | The call link was copied partly or with spaces |
| "This is not a FreeTurn link, or it is damaged" | Ask the server owner for the link again |
| "This FreeTurn link is for the TCP mode (through Xray)" | SvoRay connects only with links that carry WireGuard for now |
| "The FreeTurn link has no WireGuard settings" | You need a link with WireGuard inside; ask the server owner |
| "FreeTurn links with AmneziaWG are not supported yet" | You need a link with plain WireGuard |
| "The FreeTurn client is missing from the program folder" | Reinstall SvoRay with the installer; if an antivirus removes the file, see the [FAQ](faq.md#antivirus-removes-or-blocks-svoray) |

## Your own FreeTurn server

FreeTurn is a separate open-source project; SvoRay only bundles its Windows client:

- **[hackdiaz-dev/free-turn-proxy](https://github.com/hackdiaz-dev/free-turn-proxy)** — the core,
  the server and the clients. Running a server on your own VPS is covered in its docs
  ([quick start](https://github.com/hackdiaz-dev/free-turn-proxy/blob/master/docs/quickstart.md),
  [deployment](https://github.com/hackdiaz-dev/free-turn-proxy/blob/master/docs/deploy.md),
  [link format](https://github.com/hackdiaz-dev/free-turn-proxy/blob/master/docs/uri.md),
  [troubleshooting](https://github.com/hackdiaz-dev/free-turn-proxy/blob/master/docs/troubleshooting.md)).
  SvoRay ships the client from [that project's releases](https://github.com/hackdiaz-dev/free-turn-proxy/releases)
  at a pinned version, checked with SHA-256.
- **[hackdiaz-dev/turn-proxy-android](https://github.com/hackdiaz-dev/turn-proxy-android)** — the
  Android app, which takes the same link.

For SvoRay the server has to run in UDP mode with WireGuard: the FreeTurn link must carry WireGuard
settings. Questions about the FreeTurn server itself go to its project; questions about how SvoRay
runs it go [to SvoRay](log-support.md#reporting-a-bug).

Next: [App settings →](settings.md)
