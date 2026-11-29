# FreeTurn

[← Contents](README.md) · [Русский](../ru/10-freeturn.md)

> **Coming in the next version.** For now the FreeTurn group on the Bypassing blocks page says "It
> will appear here in one of the next versions". This is how it will work.

- [What it is and when it helps](#what-it-is-and-when-it-helps)
- [What you need](#what-you-need)
- [Step by step](#step-by-step)
- [Captcha](#captcha)
- [Client ID](#client-id)
- [If something goes wrong](#if-something-goes-wrong)

## What it is and when it helps

FreeTurn carries your VPN connection **inside a VK call**. It helps when the mobile operator
switches on **whitelists**: only allowed sites open, ordinary VPN servers do not connect, but VK
calls still work.

FreeTurn is slower than an ordinary server, since the traffic goes through a call. Use it when
ordinary servers do not connect.

Under the hood it is WireGuard: SvoRay starts the FreeTurn client, the client gets access to the
VK call relay, and WireGuard goes through that relay to the FreeTurn server. If the call drops,
WireGuard simply falls silent; with the [Kill Switch](07-kill-switch.md) nothing leaks.

## What you need

- **A FreeTurn link** (`freeturn://…`). It comes from the owner of a FreeTurn server: your own,
  or of someone you trust. SvoRay has no servers of its own.
- **A VK call link.** You create it yourself in VK, in the app or on the site.

## Step by step

1. Open **Bypassing blocks → FreeTurn**.
2. Paste the FreeTurn link into **"FreeTurn link"** and press **"Add"**.
3. Start a call in VK and **do not end it** while you use FreeTurn.
4. Copy the call link, paste it into **"VK call link"** and press **"Save"**.
5. On Home, pick the **"FreeTurn · …"** server (the blue tile with a handset) and press the power
   button.

The status box shows what is going on: "Getting access to the VK relay…", "VK asks for a
captcha", "Connected through the VK relay".

## Captcha

VK sometimes checks that you are not a robot. SvoRay then says so on Home, in a tray
notification and in the FreeTurn section.

1. Press **"Open captcha"**; a page opens in your browser.
2. Solve the captcha. The connection then goes on by itself.

If the browser did not open, copy the address under the button ("Or open this address in your
browser") and open it by hand.

## Client ID

A FreeTurn server tells its users apart by a **Client ID**. When the link carries one, SvoRay
shows it in the status box once the connection is added. The server owner has to add this Client
ID to the allowed list, or the server does not let you in. Send it to the owner if they ask.

## If something goes wrong

| What you see | What to do |
| --- | --- |
| The connection dropped | The call ended. Start a new one, paste its link, press "Save" |
| "VK asks for a captcha" | "Open captcha" and solve it |
| It is slow | That is expected. For experts: more streams under "More: FreeTurn" |
| It does not connect at all | Check that the call is going and that the server owner allowed your Client ID |
| "The FreeTurn client is missing from the program folder" | Reinstall SvoRay with the installer |
| "This FreeTurn link is for the TCP mode" | Only links that carry WireGuard are supported for now |

Next: [App settings →](11-settings.md)
