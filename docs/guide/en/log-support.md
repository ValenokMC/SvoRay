# Log and support

[← Contents](README.md) · [Русский](../ru/log-support.md)

- [Log](#log)
- [Support](#support)
- [Reporting a bug](#reporting-a-bug)

## Log

<img src="../../images/en/log-dark.png" alt="The Log section" width="360" align="right">

**Log** shows what the core writes: the connection, errors, where requests go. SvoRay keeps the
last 1000 lines all the time, so the log is there at once even if the section was closed.

- **The filter field** (hint "Filter, supports regular expressions") — keep only the lines with
  this text; regular expressions work.
- The **"Copy all"** icon — copy the lines to the clipboard exactly as the core wrote them.
- The **"Clear all"** icon — empty the log.
- **Update** — turn it off so the log does not scroll while you read.
- **Scroll to the end** — follow new lines.

Warnings and errors are coloured; the same line repeated in a row shows once with "×N".

The log files are in `%LOCALAPPDATA%\SvoRay\guiLogs`. For experts the section also has the
connections and proxies tabs while sing-box runs.

<br clear="right">

## Support

<img src="../../images/en/support-dark.png" alt="The Support section" width="360" align="right">

- **Write to support** — opens the support of the selected server's **subscription provider**,
  when the subscription names one. Otherwise, [SvoRay's issues on GitHub](https://github.com/ValenokMC/SvoRay/issues).
  The "?" icon at the top right of Home does the same.
- **Version** — SvoRay's version and the rights it runs with.
- Links to SvoRay, v2rayN and the Xray and sing-box websites.

Questions about your server, subscription, payment, or "this server does not work" go to your
provider. SvoRay sells no subscriptions and cannot see your servers.

<br clear="right">

## Reporting a bug

1. Check the [changelog](../../../CHANGELOG.md): it may be fixed already.
2. Open a [bug report](https://github.com/ValenokMC/SvoRay/issues/new?template=bug_report.yml) with
   the SvoRay version (Support section), your Windows version, the mode (Proxy or TUN), what you
   did and what you saw.
3. Attach the relevant lines from the Log.

> **Before sending, remove server addresses, subscription links, UUIDs and passwords from the text
> and the log.** Never attach the `%LOCALAPPDATA%\SvoRay` folder: it holds your credentials in
> clear text.

No GitHub account, or would rather not post publicly: [Telegram: @SupporBiBot](https://t.me/SupporBiBot?start=svoray).
Vulnerabilities: only [privately](https://github.com/ValenokMC/SvoRay/security/advisories/new).

Next: [Troubleshooting and FAQ →](faq.md)
