# Changelog

All notable changes to SvoRay. Dates are the release dates of the installer published under
[Releases](../../releases). Detailed Russian notes live in [`docs/`](docs).

## 0.8.13 — 2 January 2027

### Cores

Updated automatically after the generated configs passed the new cores.

- **Xray 26.12.31** (was 26.12.22): https://github.com/XTLS/Xray-core/releases/tag/v26.12.31

## 0.8.12 — 30 December 2026

### Cores

Updated automatically after the generated configs passed the new cores.

- **sing-box 1.14.12** (was 1.14.11): https://github.com/SagerNet/sing-box/releases/tag/v1.14.12

## 0.8.11 — 25 December 2026

### Cores

Updated automatically after the generated configs passed the new cores.

- **sing-box 1.14.11** (was 1.14.10): https://github.com/SagerNet/sing-box/releases/tag/v1.14.11

## 0.8.10 — 24 December 2026

### Fixed

- TUN restarts now wait for Windows to release the adapter. When Wintun gets stuck,
  SvoRay stops retrying and offers a one-time driver reset when safe, or asks for a PC restart.

## 0.8.13 — 2 January 2027

### Cores

Updated automatically after the generated configs passed the new cores.

- **Xray 26.12.31** (was 26.12.22): https://github.com/XTLS/Xray-core/releases/tag/v26.12.31

## 0.8.12 — 30 December 2026

### Cores

Updated automatically after the generated configs passed the new cores.

- **sing-box 1.14.12** (was 1.14.11): https://github.com/SagerNet/sing-box/releases/tag/v1.14.12

## 0.8.11 — 25 December 2026

### Cores

Updated automatically after the generated configs passed the new cores.

- **sing-box 1.14.11** (was 1.14.10): https://github.com/SagerNet/sing-box/releases/tag/v1.14.11

## 0.8.10 — 24 December 2026

### Fixed

- Older JSON subscriptions and saved custom configs with a single server per outbound
  now use the flat settings required by Xray 26.12.22 and later.

### Cores

Updated automatically after the generated configs passed the new cores.

- **Xray 26.12.22** (was 26.11.9): https://github.com/XTLS/Xray-core/releases/tag/v26.12.22

## 0.8.9 — 24 December 2026

### Added

- In TUN mode, **Bypass VPN for torrents** sends known torrent clients and detected BitTorrent
  traffic directly by default. Proxy mode keeps its usual routing rules.

## 0.8.8 — 20 December 2026

### Cores

Updated automatically after the generated configs passed the new cores.

- **sing-box 1.14.10** (was 1.14.9): https://github.com/SagerNet/sing-box/releases/tag/v1.14.10

## 0.8.7 — 13 December 2026

### Cores

Updated automatically after the generated configs passed the new cores.

- **sing-box 1.14.9** (was 1.14.8): https://github.com/SagerNet/sing-box/releases/tag/v1.14.9

## 0.8.6 — 8 December 2026

### Cores

Updated automatically after the generated configs passed the new cores.

- **sing-box 1.14.8** (was 1.14.7): https://github.com/SagerNet/sing-box/releases/tag/v1.14.8

## 0.8.5 — 7 December 2026

### Added

- **Kill switch: SSH to the VPN server, for experts.** With the kill switch on, other programs
  reach the VPN server's address only on the server's own port and on the web ports (80, 443),
  which keeps SSH to one's own server out of reach. A new switch in Network → Kill switch →
  "More about the kill switch" (shown with the settings for experts) also allows SSH (TCP 22) to
  that address. It is off by default and applies within two seconds, without a reconnect. SSH to
  the server then goes past the VPN in the open, which the switch's description says; other ports
  and every other address stay blocked as before.

## 0.8.4 — 7 December 2026

### Changed

- **The navigation rail shows icons only.** The short names under the icons (0.8.3) came out in
  the window's v2rayN font rather than SvoRay's, and names of different lengths made the strip
  look uneven. The rail is now a 56 px column of icons in even 40 px squares, as in VS Code or
  Discord; hover an icon for the section's name, which screen readers still read. The page gets
  the 24 px the rail gave up.

## 0.8.3 — 6 December 2026

### Added

- **Game folders show where they are.** In the Routing page's "Game mode" group, every game,
  library and launcher SvoRay found by itself now shows its folder path (cut in the middle when it
  is long, the whole path in the tooltip, "Copy path" on right-click), with a button that opens
  the folder in Explorer. A library found on several drives is one row with a line per folder.
  Your own game folders have the same button, and a folder that is no longer there is marked
  "Folder not found". A refresh button searches for games again. Folders open with your rights,
  not SvoRay's administrator rights, and only existing folders on a local drive are opened.
- **"Auto (fastest)" fails over inside the core.** For a subscription with "Auto (fastest)" on,
  the VPN core now keeps up to three of the subscription's servers in reserve and checks them
  every 30 seconds (every 2 minutes on a metered connection), each through the server itself.
  When the server in use stops answering, new connections go through a reserve server at once:
  no reconnect, no restart of the core and no gap in the kill switch. Home shows the server the
  core actually uses, and SvoRay then makes it its choice; the moves to a clearly faster server
  and the move to the other core's servers work as before. The kill switch lets the core reach
  the reserve servers, on their own ports, and no other server. Xray uses a balancer that
  prefers the chosen server, sing-box a URL-test group in front of the server selector. Not for
  WireGuard, FreeTurn, WARP, chains or custom configs; with "Auto (fastest)" off the core's
  config is exactly as before.

### Changed

- **The navigation rail shows a name under every icon.** The menu (☰) button and the panel that
  slid out over the page are gone: the rail on the left is a little wider and each section is an
  icon with a short name under it, always in view, the way Teams, Slack and Outlook do it. Home
  is the first item at the top; Log, Support and Classic v2rayN, the update button and the
  connection dot stay at the bottom. The full name is still the tooltip. The option to pin the
  menu beside the page is removed with the panel; the version is on the Support page.
- **A failing server is noticed sooner.** SvoRay now also reads the running core's log: when many
  connections through the server fail within a few seconds (it cannot be reached, refuses, or its
  TLS or REALITY handshake fails, for several different sites), the check that normally runs once a
  minute runs at once, and a second one ten seconds later. The usual rules still decide what
  follows: two failed checks in a row, the minimum time between moves, no moves for speed during a
  game, and the longer intervals on a metered connection. With "Auto (fastest)" on, the move to a
  server that answers comes sooner; without it, the "No response from the server" notice comes
  sooner, and the server is never switched. Failures of direct and blocked routes and of names
  that do not exist are not counted, and the early check runs at most once a minute (every four
  minutes on a metered connection). sing-box reports these failures at its default log level;
  Xray reports most of them only at the "info" level, so with Xray the minute check still finds
  most of them.

## 0.8.2 — 6 December 2026

### Added

- **The domain list can be switched off.** The Routing page has a third choice, "Don't use the
  list": the list stays saved but routes nothing, so only the server's routing (the
  subscription's rules) and SvoRay's own rules apply, and everything else goes through the VPN.
  The list stays editable, marked as not applied, and works again once one of the other two
  choices is picked. Home shows the routing as from the server or all via VPN, and does not
  offer the Russian sites set while the list is off.
- **"Delete all" for the domain list.** One button under the list empties it after a
  confirmation that says how many domains will go; like any other edit it applies on Save.

### Changed

- **FreeTurn client updates arrive like core updates.** The core update bot now also follows
  free-turn-proxy: a new release of the same major version (5.x) that has been out for 48 hours is
  pinned, checked and released by itself. The release gate runs the client's help (offline) and
  stops a release whose client no longer takes a flag SvoRay passes. A new major version is never
  shipped automatically; it opens an issue, because it may need changes in SvoRay, as client 5.0
  did with the VK sign-in.
- **Automatic updates (App → Updates).** Updates are still offered as before and install when you
  click. If an offered update is still not installed a week after it was first offered ("Later"
  does not restart the week), SvoRay installs it by itself: never while a game is running,
  preferably when nobody has used the computer for a few minutes or SvoRay is in the tray, and
  in any case within about a day. A short notification comes first. The installer is checked
  against `SHA256SUMS.txt` exactly as for a click, and a failed install is tried again at the next
  check (three times at most per version). On by default; switched off, updates install only
  with a click.
- **After an update SvoRay comes back as it was.** It returns to the tray if that is where it was,
  and reconnects if the VPN was on, in the same mode and with the kill switch. During the few
  seconds the installer runs the kill switch is down, as it always was during an update.

## 0.8.1 — 6 December 2026

### Security

- **The installer stops only SvoRay's own programs.** Before installing or uninstalling it used
  to close every `xray.exe` and `sing-box.exe` on the PC, including other programs' cores; now it
  closes only the programs inside the SvoRay folder. Removing settings on uninstall still asks
  first, and skips a data folder that is a link.
- **Starting with Windows and the kill switch check where SvoRay runs from.** A copy of SvoRay
  in a folder that programs without administrator rights can change (a ZIP unpacked into
  Downloads) is not set up to start with Windows, and the kill switch does not let it through;
  the log and the Log page say why. The installed SvoRay is not affected.
- **The kill switch comes back after the Windows firewall service restarts.** Such a restart
  removes the kill switch's filters; SvoRay now notices it within a few seconds and puts them
  back, instead of showing the kill switch as on.
- **The PAC file server answers each request on its own, with a time limit,** so a program that
  connects and sends nothing can no longer stop the system proxy's PAC file from loading.
- **Logs leave out the account name and subscription addresses.** Paths in the user's folders
  are written as `%LOCALAPPDATA%` and `%USERPROFILE%`, and a failed subscription refresh is
  logged with the kind of error, without the server's address.

### Changed

- **Updates keep working when GitHub's API limit is used up.** GitHub allows 60 API requests an
  hour to one address, and a shared address (an office, a mobile network) can use them all, which
  used to look like "no update found". SvoRay now notes when the limit ends, stops asking the API
  until then, and finds the latest release through its web page and downloads the installer from
  the `releases/latest/download` address; the installer is still checked against `SHA256SUMS.txt`.
- **The release gate fails on sing-box deprecation warnings.** A generated config that makes
  `sing-box check` print "deprecated" now stops a release unless the message is listed, with a
  reason, in `build/core-warnings-allowlist.txt`. The gate also runs on pull requests that change
  the build scripts, the core pins or the config generation.
- **Third-party GitHub Actions are pinned to a commit.** The workflows no longer follow a movable
  tag. Release notes written by the bot are in Russian as well as English.
- **The fragment setting says it is for Xray.** With sing-box the switch splits the TLS handshake
  with sing-box's own fixed settings, and the packets, length and interval fields do not apply; the
  hint on the Bypassing blocks page and the log now say so.
- **The program declares Windows 10 and 11 support** in its manifest, so Windows no longer treats it
  as an older program. Tests now also cover settings and updates in a Cyrillic folder.
- **FreeTurn moves to free-turn-proxy 5.1.0 and signs in to VK instead of solving a captcha.**
  Client 5 no longer joins a VK call anonymously: it joins from your VK account. The first time a
  FreeTurn connection needs it (or when you press "Sign in to VK" in the FreeTurn section or on
  Home), SvoRay opens a "Sign in to VK" window that shows only VK's own pages; it closes by itself
  once you are signed in, or with "Done". SvoRay keeps only the VK session, in its data folder,
  and passes the client the path to that file, never the cookies on the command line or in the
  log. When VK ends the session, FreeTurn stops trying and SvoRay asks you to sign in again;
  "Sign out of VK" deletes the saved session. The captcha window and its "Open captcha" button
  are gone, and the old "manual captcha" flag in `freeturn://` links is ignored.
- **FreeTurn takes VK WorkSpace guest links** (`https://calls.myteam.mail.ru/join/…`) as the call
  link. They need no VK account.

### Fixed

- **Links open when Windows is installed on a drive other than C:.** SvoRay now looks for
  Explorer in the real Windows folder.
- **Happ routing entries with a backslash now apply.** A pattern such as `regexp:\.ru$` from a
  subscription's routing profile was left out because of the backslash; it is accepted in
  `regexp:` entries only (quotes, commas and control characters are still refused).
- **Fewer errors in the log.** Measuring servers for "Auto (fastest)" no longer fails now and
  then when many servers answer at once, and the start and every subscription refresh no longer
  log an unhandled interaction.
- **A subscription can be refreshed when its provider's domain is blocked.** With the VPN on,
  SvoRay now fetches the subscription through it first and directly second (and through the VPN
  once more if it came up meanwhile). The hosts of your subscriptions are always sent through the
  VPN, even when a direct rule of yours or the provider's (such as a whole `.ru` zone) would
  otherwise send them straight out.
- **An "expired" or error page no longer replaces the provider's rules, name and usage.** Only an
  answer that brought servers updates them; before, such an answer kept the servers but still
  overwrote the subscription's routing profile, title and traffic figures.
- **The automatic refresh no longer undoes your edits.** After a refresh the scheduler saved its
  old copy of the subscription, which could roll back a change you had just made and what the
  refresh itself wrote (title, usage, rules); it now writes only the time of the attempt. If the
  active server vanishes from the list, SvoRay picks another one of the same subscription, not
  the first of all.
- **Autostart waits for a real network.** At logon SvoRay waits (up to a minute, then goes on) for
  an adapter with a default gateway, not for any adapter such as Docker's or WSL's. After the
  computer wakes from sleep the network is checked again and TUN reconnects if the address it
  was bound to is gone. Only one SvoRay runs on the computer, also when a second user logs in.
- **The kill switch no longer works the UI thread every two seconds.** The folder of the cores
  is scanned only when it changes, off the interface thread, and a program it will not trust is
  reported once instead of every two seconds.
- **The kill switch learns the server's address after a network change.** The address is looked
  up again when the network changes, and an empty lookup at startup (no network yet) is retried
  with growing pauses.
- **A metered connection (a phone's hotspot) is spared.** When Windows marks the connection as
  metered, the "Auto (fastest)" rounds and subscription refreshes run four times less often and
  the background checks for new releases and geo files are skipped; the buttons still work.
- **The TUN address avoids your networks.** If 172.18.0.1/30 overlaps a network the computer is
  already on (Docker, WSL, a router), SvoRay picks the next free /30 address; without an overlap
  nothing changes, and an address set by hand is kept.

### Network

- **"Auto (fastest)" can leave a dead server for one on the other core.** When the server in use
  and every server of the same core (Xray or sing-box) stop answering, the subscription's servers
  on the other core are measured too, and the fastest that answers is used; the core restarts for
  it, as when you pick such a server yourself. The same rules as for any dead server apply (two
  failed checks in a row, at least 2 minutes between moves). Moves for speed stay within the
  running core.
- **TUN picks up a better network.** When Ethernet is plugged in while Wi-Fi is up (any network
  Windows itself now prefers), TUN reconnects to use it, except while a game is running. If no
  network is named by Windows, SvoRay prefers a real network over another VPN's or a virtual
  machine's adapter.
- **A second VPN is reported.** When another VPN (WireGuard, OpenVPN, Tailscale and the like)
  carries the computer's traffic, TUN says so once and writes it to the log; SvoRay's traffic
  then goes through that VPN too, as before.
- **TUN on PPPoE and mobile networks uses a smaller MTU.** When the network carries less than
  1500 bytes (PPPoE: 1492), the TUN adapter's MTU is set 80 bytes lower, so large UDP packets
  through Hysteria2, TUIC, WireGuard and FreeTurn are not lost. Other networks keep 1500.

## 0.8.0 — 5 December 2026

### Security

- **A subscription that sends a whole Xray or sing-box config gives SvoRay its servers only.**
  The same goes for such a config pasted with Ctrl+V or read from a QR code. SvoRay builds the
  config the core runs around those servers, as for any other server, and keeps only the fields
  that describe a server in it (custom outbounds too). The routing rules inside such a config
  still apply, like a Happ routing profile: rules with sites, addresses, ports, networks and
  protocols go through the VPN, direct or blocked as the provider wrote them; other rules are
  left out. A custom config (one saved earlier from a subscription, or your own) now runs without
  log files, listens only on this PC, and leaves out management APIs, experimental features and
  other file paths; a subscription's next refresh replaces its old configs with servers.
- **Direct rules from a subscription are checked for width.** In the Happ routing profile (the
  `routing` header and `happ://routing` links) everything works as in Happ, including whole zones
  such as `domain:ru`; only `0.0.0.0/0`, `::/0`, prefixes shorter than /8 (IPv4) or /16 (IPv6),
  empty or negated geo lists and patterns that match almost any site (`regexp:.`) are left out.
  Direct rules taken from a full Xray or sing-box config are stricter: a whole zone such as
  `.ru` or a pattern that matches a zone is left out too. Local ranges that never leave your
  network (`224.0.0.0/4`, `fe80::/10`, `fc00::/7` and the like) are always kept. The log says
  what was left out. With sing-box, a rule whose sites or addresses all
  come from the provider's own geo file (which sing-box cannot read) is left out too, instead of
  applying to its port or network alone.
- **A subscription answer is read up to 16 MB, with a time limit.** A larger or endless answer
  is refused instead of filling the memory.
- **Links open in your browser with your own rights.** Support, release notes, help and
  documentation links (and the captcha page without WebView2) now open through Windows
  Explorer, and only `http`/`https` addresses are opened (a provider's support link may also be
  a `tg://` one). Before, the browser could start with SvoRay's administrator rights.
- **Cleanup in the data folder no longer follows links.** Removing old logs, temporary files
  and test configs skips a folder that is a junction or symbolic link, and deleting a temporary
  folder removes links inside it without entering them.
- **SvoRay ignores inherited `WEBVIEW2_*` and `DOTNET_STARTUP_HOOKS` variables.** They are
  removed at start, so the captcha window always uses the installed WebView2 Runtime and
  SvoRay's own profile folder, and the cores and the FreeTurn client never get them.
- **The kill switch's exceptions are narrower and complete.** Other programs reach the VPN
  server's address only on the server's own port and protocol and on the web ports (80, 443),
  where the server's type tells them for sure; SOCKS, Hysteria2 with port hopping or a realm,
  WireGuard through FreeTurn, XHTTP with separate download settings, custom configs and groups
  keep every port. DHCP is allowed only to the broadcast address and the local ranges (DHCPv6 on
  the link), and Windows' Mobile Hotspot can now hand out addresses while the kill switch is on.
  `100.64.0.0/10` (carrier-grade NAT, Tailscale, ZeroTier) and `192.0.0.0/24` count as the local
  network.

### Changed

- **Access from the local network now needs a password; the cores' control APIs need a secret.**
  "Access from the local network" always uses a port of its own (the local port + 2) with a
  login and a generated password, which Network shows so other devices can be set up; the main
  port stays on this computer only. It stays off on networks Windows marks as Public. If it was
  on before, SvoRay moves it to the new port, generates a password and shows the port, login and
  password once at start. The sing-box control API and the PAC file answer only SvoRay.

### Fixed

- **A bad subscription answer no longer wipes the server list.** A page from a CDN, "expired",
  a cut-off or empty answer used to delete the subscription's servers before the answer was read,
  and after a restart the VPN had no profile to connect. Now the new list replaces the old one only
  when it holds servers (and is not under a fifth of a list of ten or more), in one step. After
  three failed refreshes in a row SvoRay says the subscription is not updating and when it last
  did. When the server in use disappears from the list, the choice stays within that subscription
  and a notice tells which server it moved to.
- **A server given by a domain connects in networks that block or poison 1.1.1.1.** The name was
  resolved only through `1.1.1.1:53`, and the kill switch learned the address from Windows' DNS,
  so a different answer (CDN, geo-DNS, poisoning) left the core dialling an address the kill switch
  did not permit. Now the name is resolved once: DNS over HTTPS by address (1.1.1.1, 8.8.8.8,
  Yandex 77.88.8.8), then the network's own DNS (first for `.ru`, `.su`, `.рф`). The kill switch
  gets those addresses and the core gets the same ones as DNS `hosts`, so it needs no lookup to
  find its server. Direct domains use the same chain, ending with the network's DNS servers.
- **Names of the home network resolve.** `router.lan`, `nas.home.arpa`, `*.local`, `*.internal`,
  `*.localdomain` and single-word names go to the router's DNS from the core (the kill switch lets
  the core through), and in proxy mode these suffixes are exceptions of the system proxy.
- **A kill switch that cannot go up is no longer silent.** If Windows refused the firewall
  filters, SvoRay showed one short notice and connected anyway: "VPN on", with nothing between
  a dropped tunnel and a direct connection. Now the power button does not connect: Home says
  why and offers "Connect without Kill Switch". A connection started at logon or restored
  from last time still connects, since leaving it off would send everything direct, but Home
  marks it in red, the tray tooltip says so, and a Windows notification reaches a minimised
  window. SvoRay keeps retrying, says once when it works again, and filters that could not be
  updated for a new tunnel are reported once after a few tries instead of being logged every
  two seconds.
- **The kill switch description says what it does not cover.** It promised that nothing would
  ever go out directly. It now names the gaps: direct routes, the time SvoRay is closed,
  updating or not yet started, a Wi-Fi hotspot and virtual machines, programs that ignore the
  system proxy in proxy mode (they get no internet), and blocked incoming port forwards. The
  update dialog says the kill switch is off while the installer runs.

### Reliability

- **A core that dies on its own is started again.** When Xray or sing-box exits while the VPN
  should be on, SvoRay restarts it after 2, 5, 15 and then 60 seconds, at most five times in ten
  minutes; a minute of healthy running starts the count over. When the attempts run out, the home
  screen shows the error and a tray notification says so. The exit code and the last lines the
  core wrote go to the log file. The kill switch keeps blocking meanwhile.
- **FreeTurn no longer gives up for good.** After six quick failures it shows a red state and a
  notice, then tries again after 1, 2, 5 and 10 minutes. The text tells an invalid or expired
  VK call link from a network problem.
- **Clear start errors.** A start that fails now says which of the common causes it was: the
  port is taken (and by which program, when it can be told), the core file is missing (with a hint
  about antivirus exclusions), or the TUN adapter is stuck.
- **Windows on ARM64 is refused by the installer** instead of installing a TUN mode that cannot
  work there; the README says so.
- **Settings survive a crash or a power loss.** `guiNConfig.json` is written to a temp file that
  is flushed to disk and then swapped in, the previous version stays as `guiNConfig.json.bak`,
  and saves no longer overlap. If the file is missing, empty or damaged at start, SvoRay restores
  it from the backup and logs it.
- **A damaged database no longer stops SvoRay from starting.** The broken file is kept aside
  (`guiNDB.db.broken-<date>`) and a new one is created; a good one is copied once a day, the last
  three copies kept.
- **Old update installers are cleaned up.** Only the installer of the version being downloaded
  stays, in every sub-folder of SvoRay's own download folder, and links to other folders are not
  followed.
- **Windows logoff and shutdown reset the system proxy and save the settings first.** At start,
  SvoRay also clears a system proxy that still points at its port when it is not in proxy mode
  (after a crash). A saved time in the future (a wrong clock) no longer holds back subscription
  refreshes, geo updates or the app's update offer. A single day's log file is archived past
  10 MB.
- **"No response from the server" is now shown.** While connected, SvoRay checks every minute
  whether anything comes through the server in use, with or without "Auto (fastest)". After two
  failed checks the home screen says so, with "Reconnect" and "Pick a server"; the notice goes
  when the server answers again. Without "Auto" it only reports and never switches the server.
  When the network has a gateway but Windows reports no internet, it suggests a sign-in page
  instead: turn off the VPN, sign in, and turn it on again.
- **"Auto (fastest)" is harder to fool.** A move away from a server that does not answer needs
  two failed checks in a row, not one; moves keep a minimum distance (10 minutes for speed, 2
  for a dead server). While rounds keep failing, they are repeated after 2, 4, 8 and then 15
  minutes, and not at all while the network has no gateway.

### Network

- **The default TLS fingerprint is "chrome".** A config that had none gets it once; a fingerprint
  you choose is kept, and sing-box now uses it for servers whose link names none (Reality in
  sing-box always runs with uTLS).
- **The home screen offers once to send Russian sites directly.** When the routing list is empty,
  a notice asks whether to add the RU set; nothing changes unless you accept. Lists that already
  have rules, and subscriptions that bring their own routing, are left alone.

## 0.7.3 — 4 December 2026

### Cores

Updated automatically after the generated configs passed the new cores.

- **sing-box 1.14.7** (was 1.14.6): https://github.com/SagerNet/sing-box/releases/tag/v1.14.7

## 0.7.2 — 2 December 2026

### Security

- **Paths from subscriptions, restored backups and the data folder stay where they belong.**
  SvoRay runs elevated. A rule-set name in a subscription's routing rules could point sing-box at
  a `.srs` file outside the rule-set folder; it now gets only a plain name, as the rule-set
  download already did. A custom server's address, which a restored backup (or any program of
  the user, through the data folder) can set, could make SvoRay delete a file anywhere when the
  server or its subscription was removed, and "Edit" in the classic editor would have run
  whatever it named with administrator rights. Now only v2rayN's own copy in the config folder
  is deleted or opened, and a file that is not a config (.json, .yaml, .txt, .conf) opens in
  Notepad. A custom config, PAC file, custom rule-set file or tray icon on a network share is no
  longer opened, and the classic settings window reads fonts only as the App page does. Found by
  CodeQL.

### Fixed

- **TUN on a network with IPv6 (a phone's hotspot, for one) no longer makes some programs hang.**
  SvoRay takes IPv6 into the tunnel so nothing goes past the VPN, but the tunnel has no IPv6
  address, and connections over it timed out. While that is so, DNS answers now leave IPv6
  addresses out, and programs use IPv4 at once.
- **TUN reconnects after a move to another network.** The VPN stayed bound to the address the
  computer had when it connected. After a change of Wi-Fi, or a start before the network was up,
  nothing got through, though SvoRay still showed "connected". SvoRay now notices and reconnects by
  itself; the kill switch stays on meanwhile.

## 0.7.1 — 1 December 2026

### Cores

Updated automatically after the generated configs passed the new cores.

- **sing-box 1.14.6** (was 1.14.4): https://github.com/SagerNet/sing-box/releases/tag/v1.14.6

## 0.7.0 — 30 November 2026

### Added

- **Auto (fastest) for each subscription.** A subscription's card on the Subscriptions page has
  the switch «Automatically the fastest server», and the server list on Home gets the row «Auto
  (fastest)» at the top of that subscription. While it is on, SvoRay measures the real delay of
  every server of the subscription (each through a separate test core, not through the tunnel)
  3 seconds after connecting, every 15 minutes and at once when two checks a minute apart find
  the connection not answering, and moves to a server only when it is clearly faster: by 25% and
  30 ms (10% and 10 ms in the first round after connecting), or away from one that does not
  answer. While a game is running it only leaves a server that does not answer, so a match is not
  cut for a few milliseconds. The switch happens inside the running core, so the tunnel and the
  kill switch stay up. Home shows which server is in use («In use: Germany · 48 ms»), a short notice
  says when it moves, and picking a server by hand turns automatic choice off for that
  subscription.
- **SvoRay's own title bar.** The window draws its title bar in its own colours, joined with the
  navigation, with the minimise, maximise and close buttons in SvoRay's style. Hovering the
  maximise button opens Windows 11's snap layouts; dragging, double-clicking and snapping work as
  in any window, and a maximised window fits its monitor exactly. Notices show in the middle of
  this bar instead of covering the page or resizing the window.
- **FreeTurn: a way through mobile whitelists over VK calls.** A `freeturn://` link from the
  owner of a [free-turn-proxy](https://github.com/hackdiaz-dev/free-turn-proxy) server is added
  like any other link and becomes a WireGuard connection. On connect SvoRay starts the bundled
  FreeTurn client 4.2.1 in the background, without administrator rights, and like the cores
  only from a program folder no one but an administrator can change; it carries WireGuard
  through the TURN relay of a VK call, which operators leave open when only whitelisted sites
  work. The client's own traffic goes around the TUN tunnel, the kill switch lets it through,
  and when it stops WireGuard simply falls silent, so nothing leaks past the tunnel. The FreeTurn
  section of the "Bypassing blocks" page adds such links, keeps the VK call link, shows whether
  the relay is up and offers the captcha page; SvoRay opens it by itself when a link comes
  without a call link. When VK asks for a captcha, it opens in a small window of SvoRay's own,
  «Капча ВКонтакте», which shows only the FreeTurn client's page and VK and closes by itself
  once the captcha is solved; SvoRay then says FreeTurn is connecting. From the tray, the home
  screen and a tray notification offer it with one click instead. Without the WebView2 Runtime
  the captcha opens in the browser as before, and SvoRay comes back to the front once it is
  solved (from the tray only if it was on screen when asked). The client's output is in the log, with secrets
  masked. The call link survives subscription refreshes, and a client that keeps failing
  stops trying until the next connect. A short folded guide in the section explains FreeTurn to
  someone new to it, step by step, and links to the detailed guide in the docs and to the
  free-turn-proxy project for those who want a server of their own. With
  settings for experts on, «Дополнительно: FreeTurn» sets the number of streams, streams per VK
  login and the transport to the VK relay over what the link says. Links for FreeTurn's TCP mode
  and with AmneziaWG are refused for now.

### Changed

- **The light theme, the accent and the font size now change SvoRay's window.** They used to
  change only the classic v2rayN screens. Light, Dark and «As in Windows» now recolour the whole
  window at once, without a restart: Home, every page, the editor panel, notices, the tray menu,
  SvoRay's dialogs and the title bar. **«As in Windows» is the default, so on a computer where
  Windows uses its light mode the whole SvoRay window turns light after this update;** pick «Dark»
  on the App page to keep the dark look. The light theme is soft (grey page, off-white cards, no
  pure white), and the dark look is unchanged. The theme list no longer has both «Default» and
  «As in Windows», which meant the same. A picked accent colour replaces the mint everywhere, a shade lighter or
  deeper where it would otherwise be hard to see. The font size scales every text of the window;
  the list offers 10 to 16, the sizes it lays out well.
- **Accent colours have Russian names.** The list showed MaterialDesign's English names (Yellow,
  Amber, Purple); it now names them in the interface language. The stored value is unchanged.
- **«More» sections say what they hold.** The collapsible «For experts» groups under the settings
  looked nested in each other and did not say what was inside. Each is now a card of its own
  under the group it extends, titled by its contents («More: DNS», «Server tests», «v2rayN rule
  sets») with a one-line list of what opening it shows. The switch that shows them is still
  «Show settings for experts» on the App page.
- **Routing shows the games found automatically.** The game mode group on the Routing page listed
  only the folders added by hand, so there was no way to tell which games actually bypass the VPN.
  Under them is now a read-only list «Found automatically»: each game, library, launcher and
  anti-cheat SvoRay found on its own, with the launcher that reported it and the full path in a
  tooltip. It comes from the same detection the routing runs on connect, scanned in the
  background while the page says it is looking.
- **Colour tiles for servers without a flag.** The icons of WARP, FreeTurn and other servers with
  no country flag were grey outlines next to colourful flags, and the eye did not tell them apart.
  They are now tiles of the flags' size and shape with a white symbol: orange with a shield for
  WireGuard and WARP, blue with a handset for FreeTurn, grey-teal with a server for the rest. On
  Home (the open list and the chosen server), on the Servers page and in the tray menu. The
  colours have a dark-theme and a light-theme shade.
- **Notices drop in at the top.** The short messages after an action (Kill Switch on or off,
  saved, copied, a failed download) used to appear at the bottom of the window as one more line
  of the interface. They are now a card at the top of the window, over the page and the editor
  panel, with an icon for what happened: a check for done, an "i" while something is under way,
  a warning sign and a red mark for errors. The card fades in, and goes by itself after a few
  seconds; errors and warnings stay a little longer. Home and every section use the same card.
- **Servers without a flag get an icon.** On Home, in the open server list, on the Servers page
  and in the tray, a server whose name has no country flag now shows an icon instead: a shield for
  WireGuard and Cloudflare WARP, a phone for FreeTurn and a server for any other. They no longer
  blend in with the subscription's servers. The tray list shows flags as pictures too, like Home.
- **One window instead of two modes.** There is no longer a simple and an advanced mode with a
  window that changes shape between them. SvoRay is one window (560×780 by default, never resized
  by the app itself) with a navigation on the left: Home, Servers, Subscriptions, Routing,
  Network, Bypassing blocks and App, and at the bottom Log and Support. Home is the familiar main
  screen. By default the navigation is a narrow strip of icons with their names in tooltips; the
  ☰ button slides out the full list over the page, and a click beside it, Esc or picking a section
  puts it back. In a window wider than about 820 points the list can be pinned beside the page,
  and SvoRay remembers that. Every section has its own page now; v2rayN's own windows stay one
  click away under "Classic v2rayN" at the bottom of the navigation, with a "Back to SvoRay" bar
  on top of them, and the classic window keeps a size of its own.
- **App, Log and Support sections.** *App* holds the look (theme, accent colour, font size,
  language), startup (autostart and starting hidden in the tray, moved here from the main screen),
  SvoRay's own update (moved from the main screen's footer), the geo file update interval and
  backup to and restore from a file. With the new "Show settings for experts" switch it also
  shows the font, hardware acceleration, restarting as administrator, rule sources, v2rayN's core
  and geo checker (with a warning that SvoRay pins the core versions itself), WebDAV backup with a
  masked password, hotkeys, test addresses, data tools, the core of each protocol and the full
  config templates (with a warning that they turn off SvoRay's routing). Hotkeys can now switch
  the VPN on or off and switch Proxy/TUN instead of setting v2rayN's system proxy modes, and they
  work as soon as they are saved. Settings are saved with the "Save" bar; only the fields that
  were changed are written. *Log* shows the core log with a filter, copy, clear, pause and
  scrolling; for experts it also shows sing-box's connections and proxies while sing-box runs.
  *Support* has the support bot, the version, "Powered by v2rayN" and the cores' websites. The
  main screen no longer has the language switch and the autostart row. Its footer is one quiet
  link with the state of SvoRay's own update ("Up to date", "Check for updates" or "Update to
  X.Y.Z"); a click checks at once and says so when nothing newer is out. While a
  newer SvoRay is known or downloading, an update button with a dot sits at the bottom of the
  navigation on every section, with the download progress in the wide panel.
- **Routing is a section of the window.** The "Routing →" row on Home opens the Routing section
  instead of a separate window. It holds what the window had: the server's rules, how the domain
  list applies, the domains (paste many at once, Enter adds, the set for Russia) and, in a group
  of its own, the game folders of game mode. Changes wait for "Save" in the bar at the bottom,
  as in the other sections. With "Show settings for experts" on, a "For experts" group shows
  v2rayN's rule sets: pick the active set, add, delete, import the built-in ones, set the domain
  strategy for Xray and sing-box, and edit a set and its rules in a panel inside the window, with
  a searchable list of servers for a rule's outbound. The "SvoRay" set is marked as created
  automatically: it can be viewed and copied, not edited, since SvoRay rebuilds it on every save
  and connect.
- **Servers section.** The server list moves out of the classic v2rayN table into its own page:
  rows with the flag, name, delay (coloured) and speed, the active server marked, chips for «All»,
  each subscription and the servers added on their own, a search and «Ping all». «Add» takes
  links from the clipboard (Ctrl+V), QR codes from the screen or an image, or a server of any
  protocol by hand. Each server's menu checks it (tcping, real delay, UDP, speed), shares it as a
  QR code, copies its link, edits, clones, moves or deletes it (with a question first); several
  servers can be selected for the same actions. Address, port, transport, TLS, subscription and
  traffic are in the server's side panel instead of table columns. A server is edited in a panel
  inside the window with every field v2rayN had, grouped into main, transport and TLS/Reality; the
  fields for experts, the export and the policy-group commands show with "Show settings for
  experts" on. Policy groups and proxy chains still open their own window for now. The list can
  be sorted by any column the old table had. Removing the servers that failed a check now asks
  first, and so does closing an editor that holds unsaved changes.
- **Subscriptions section.** Each subscription is a card with its name, the number of servers,
  the traffic left and the expiry date the provider reports, when a download last brought its
  servers and how often it updates by itself, and the buttons Update, Share (QR code and link),
  Edit and Remove. At the top are "Add subscription", "Update all" and one choice of how to
  download: directly or through the VPN; it replaces the four update items of v2rayN's
  subscription menu. Adding and removing work as on the home screen: a link that brings no
  servers is not kept, a new one is downloaded directly and its first server is selected, and
  removing asks first. Under "More options" a new link can get the User-Agent, HTTP headers,
  conversion and name filter some providers need before they serve anything, and a group
  without a link can be created for servers added by hand. Editing opens in a panel inside the
  window: name, link and automatic update for everyone, and for experts the extra links, name
  filter, conversion, User-Agent, HTTP headers, order, previous and next proxy (picked from a
  searchable list), the core and SOCKS port for custom configs, and a note. An update from this
  section that works also restarts the subscription's automatic-update interval.
- **Network and Bypassing blocks sections.** Network holds the proxy port and its exceptions,
  access from the local network (a separate port with a login; the password is masked), the kill
  switch (the same switch as on Home), DNS and, for experts, TUN, the inbound and the core's log
  and sing-box's cache file. Bypassing blocks
  holds fragmentation and the TLS fingerprint and, for experts, the fragment parameters, Mux,
  Hysteria's bandwidth and the User-Agent. Each section has links to its groups at the top, and
  the expert groups show only with "Show settings for experts" on. What SvoRay sets itself on
  every connect (the DNS servers, the TUN stack, MTU and routes) is shown read-only, marked
  "set by SvoRay". A save writes only the fields you changed. The Chinese DNS presets and the
  China-only hints of v2rayN's windows are gone.
- **Matching buttons above the server on Home.** "Update", "Add" and "Replace" now each show an
  icon and a short word, instead of a lone ↻ icon next to two plain words. The tooltips are
  unchanged.
- **Thin rounded scroll bars.** Pages, the editor panel, open lists, menus, the log and SvoRay's
  dialogs scroll with a thin rounded bar with no arrows on a clear track, which grows a little
  and lightens under the pointer. "Classic v2rayN" keeps its own scroll bars.

### Fixed

- **The cores SvoRay ships are the ones that run, from a folder only an administrator can
  change.** An installed SvoRay started Xray and sing-box from the copy of its bin folder in
  %LOCALAPPDATA%\SvoRay, made once at the first start and never refreshed, so the pinned and
  tested cores of every later update never ran. That folder is writable by any program of the
  user, while SvoRay runs as administrator: a swapped xray.exe would have run as administrator
  at the next connect. The cores now always run from the program folder; the data folder keeps
  only the geo files and rule sets. The old copies there are no longer used. The installer no
  longer offers a folder choice (Program Files), locks the program folder to administrators and
  clears its bin before each update. SvoRay refuses to start a core, and the kill switch to
  trust it, when its folder can still be changed without administrator rights, as a ZIP
  unpacked into Downloads can, and says so. v2rayN's core
  updater, which could replace the tested cores with an unchecked latest build, and its daily
  "new Xray version" notice are gone; geo files still update.
- **Notices sit in the middle of the title bar.** The notice pill was centred on the part of the
  bar left of the minimise, maximise and close buttons, so it sat noticeably left of the
  window's centre. It is now centred on the whole window and keeps the same distance from the
  buttons on both sides. A notice too long for the middle may also use the free space on the
  left, next to the buttons, so in a narrow window an error is not cut in half; only what still
  does not fit ends with "…".
- **The window no longer comes back tiny.** When SvoRay was quit while its window was
  minimised (or after starting minimised at logon), it saved the size of the minimised window,
  and the next start opened a cramped screen where everything scrolled. Only the size of the
  normal window is saved now, and a saved size smaller than the window's minimum gives way to the
  default size.
- **No empty subscription is left behind.** When a subscription pasted on the simple screen
  gives no servers on its first download (no network, a blocked host, a wrong link), it is
  removed again. Left in place, the automatic refresh from 0.6.6 later filled it in, and the
  same servers showed up twice next to the subscription added after it.
- **The Log keeps what the core wrote while it was closed.** The Log section received the core's
  lines only while it was on screen, so opening it showed what had arrived during the previous
  visit and nothing since. SvoRay now keeps the last 1000 lines all the time; the section shows
  them as soon as it opens and then adds new ones. Clear empties that history too.
- **The Log fits the window.** Long core lines no longer run off to the side with a horizontal
  scroll bar: they wrap, and the continuation is indented under the text, so the time shows where
  the next line starts. The time is short ("10:40:43"); the date is shown only for a line of
  another day. Warnings and errors are coloured, FreeTurn's lines are in a muted accent, and the
  same line repeated in a row shows once with "×N". The font is a point smaller. Copy still takes
  the lines exactly as the core wrote them.
- **"Default" instead of empty choices.** Theme, accent colour and font size (App) and the default
  TLS fingerprint (Bypassing blocks) looked empty when they were at v2rayN's default, which read
  like a fault. They now show "Default", and each list starts with it; picking it puts the
  setting back to the default. Settings nobody touched stay as they are. The font list for
  experts shows its empty entry as "Default" as well.

## 0.6.6 — 27 November 2026

Full notes: [docs/RELEASE_NOTES_0.6.6_RU.md](docs/RELEASE_NOTES_0.6.6_RU.md) (Russian).

### Changed

- **Subscriptions refresh by themselves.** Every 6 hours SvoRay downloads each subscription again,
  so a new server list and the routing the provider sends with it arrive without pressing refresh.
  A refresh that fails (offline, provider down) is tried again after 30 minutes. Subscriptions left
  at v2rayN's "never" are moved to 6 hours once; an interval set in the advanced settings, "never"
  included, is kept from then on.
- **A refresh no longer drops the connection.** After a subscription refresh, automatic or by the
  button, the routing is rebuilt and the config the core would get is compared with the one it
  runs. Only a changed server list, selected server or routing reconnects; the same list again
  leaves calls and games alone. "Reload" and switching modes still restart the core as before.
- **The provider's geo files stay current.** The geo files a provider's routing comes with, which
  it can update behind the same URL, are downloaded again once they are 20 hours old, in the
  background, so connecting never waits for it. A failed download or a file without categories
  keeps the old one; the new rules apply from the next reconnect.
- **v2rayN's geo file update follows its interval.** When it is turned on in the advanced
  settings, it now runs once that many hours have passed since the last update, instead of only
  after that many hours without a restart. It stays off by default: about 35 MB a day, and SvoRay
  uses only the private ranges from those files, which come with each release.
- **The advanced mode looks like SvoRay.** Its main window (menu, toolbar, tabs, server table,
  status bar) and the settings window take SvoRay's graphite-and-mint palette and type, in both
  the light and the dark theme; the simple screen is unchanged. Only colours and styles changed.
- **Built on v2rayN 7.25.6** (was 7.24.4); Xray 26.11.9 and sing-box 1.14.4 stay as they are.
  When Xray runs the TUN adapter, IPv6 now goes through the tunnel on a PC with a global IPv6
  address, instead of staying outside unless IPv6 was turned on in the TUN settings. The advanced mode gains
  upstream's custom outbounds, HTTP headers per subscription, MASQUE servers and Xray mux settings.
  The kill switch, server switching without a restart, the simple screen, game mode, the
  AmneziaWG relay and SvoRay's own updates work as before.

## 0.6.5 — 26 November 2026

### Changed

- **Hysteria2 uses BBR unless the link names a speed.** v2rayN's default of 100/100 Mbps switched
  on Brutal at a fixed 100 Mbps for every Hysteria2 server whose link carries no bandwidth: a hard
  ceiling on faster lines and heavy packet loss on slower ones. The default is now none, which is
  BBR, as in the official Hysteria2 client and sing-box. A config left on the old 100/100 is moved
  once; a speed typed in the settings is kept.
- **Xray 26.11.9** (was 26.7.11) and **sing-box 1.14.4** (was 1.13.15), official releases pinned in
  `build/cores.json` with their SHA-256. Xray brings the October root certificate fix and the newer
  Chrome fingerprint by default.
- **Updates are offered by themselves.** A running SvoRay looks for a new release every 6 hours,
  not only once a day at start. When one is out, the install window opens; from the tray, a Windows
  notification does, and a click on it brings the window. "Later" holds the same question back for
  a day; the footer button stays.

### Build

- Every component is pinned in `build/cores.json`, downloaded and SHA-256 checked by the build.
  `build/Verify-Build.ps1` runs the tests, a release publish, and every generated config through
  the shipped cores.
- Bots: `core-update.yml` releases a new Xray or sing-box by itself once it passes;
  `upstream-sync.yml` replays new v2rayN releases and opens an issue to merge or resolve them;
  `release.yml` builds and publishes from `main`.

## 0.6.4 — 24 November 2026

Full notes: [docs/RELEASE_NOTES_0.6.4_RU.md](docs/RELEASE_NOTES_0.6.4_RU.md) (Russian).

### Added

- **Kill Switch.** A switch on the simple screen. From the moment you connect until you turn the
  VPN off, nothing reaches the internet except through it: not while it connects, not after it
  drops, not during a switch between proxy and TUN. The tunnel, the cores, SvoRay itself, loopback,
  DHCP, the local network and the VPN server's own address (some providers serve blocked services
  there) stay open; DNS to the local network does not, since a router forwards it to the provider.
  While the switch is on, the core resolves names with its own DNS rather than through Windows. Built on the Windows Filtering Platform in a dynamic session, so Windows
  removes the filters the moment SvoRay closes, crashes or is updated, and the PC is never left
  without internet and nothing to explain it. In proxy mode only programs that use the system
  proxy keep working while the switch holds.
- **Start with Windows.** A switch on the simple screen. SvoRay registers a logon task with the
  highest run level (no UAC prompt), starts in the tray, waits for the network and connects. The
  uninstaller removes the task.

### Changed

- **Faster server switching.** Picking another server of the same subscription no longer restarts
  the core: the new server is swapped in through Xray's API (sing-box: the Clash API) while the
  tunnel and the local proxy stay up, so the switch itself takes a fraction of a second. Anything
  else - another subscription, mode or routing - still restarts the core, now without the fixed
  pauses and without removing the TUN adapter every time.
- **The status line no longer shakes the screen.** "VPN works · country · ms" after a check, and
  the other short notices, appear as a toast over the footer instead of a line that pushed the
  content past the window's edge and back.

### Fixed

- **A dead core is shown as an error.** If the core stops on its own, the simple screen no longer
  keeps saying "VPN on"; it reports the error and, with the kill switch on, that the internet is
  blocked.
- **Xray's DNS rules took effect.** The rules that send the DNS module's direct queries out
  directly came after the routing's catch-all and never applied, so those queries went through
  the proxy. With the kill switch on, the core resolves its own server through that module, and
  the query looped back into the proxy that needed the answer.

## 0.6.3 — 10 November 2026

Full notes: [docs/RELEASE_NOTES_0.6.3_RU.md](docs/RELEASE_NOTES_0.6.3_RU.md) (Russian).

### Changed

- **Country flags are pictures in the server list.** Providers put a flag emoji before a server's
  name, and Windows draws it as two letters ("DE", "FI"). The open list, the closed selector and
  the subscription headings now show the flag itself, taken out of the name. A name without a
  flag looks as before. The tray menu stays text.

## 0.6.2 — 27 October 2026

Full notes: [docs/RELEASE_NOTES_0.6.2_RU.md](docs/RELEASE_NOTES_0.6.2_RU.md) (Russian).

### Changed

- **Game mode is a TUN-only switch.** Games ignore the system proxy and connect directly in proxy
  mode anyway, so the switch is hidden there and adds no rule. The saved choice comes back with TUN.

## 0.6.1 — 26 October 2026

Full notes: [docs/RELEASE_NOTES_0.6.1_RU.md](docs/RELEASE_NOTES_0.6.1_RU.md) (Russian).

### Changed

- **The import form has two tabs, Link and File .conf.** The file tab is one large button that
  opens the file dialog. There is no drag and drop: SvoRay runs elevated, and Windows does not
  let a file from a normal Explorer window drop into it. A config pasted on the Link tab still
  imports whole.
- **Sources are managed in the server list.** The open list puts a heading over each
  subscription, with a bin that removes it, and over the servers added on their own, each with a
  cross. The last row adds a source. The "…" menu above the list is gone.

## 0.6.0 — 26 October 2026

Full notes: [docs/RELEASE_NOTES_0.6.0_RU.md](docs/RELEASE_NOTES_0.6.0_RU.md) (Russian).

### Added

- **WireGuard and Cloudflare WARP configs on the simple screen.** Choose a `.conf` file or paste
  the whole config into the import field. Configs made for AmneziaWG connect too when they only
  add client-side decoys (`Jc`, `Jmin`, `Jmax`, `I1`–`I5`), as WARP configs for AmneziaWG do: a
  small relay inside SvoRay sends the decoys ahead of every handshake, while Xray or sing-box
  carries plain WireGuard. Configs that need an AmneziaWG server (custom `H1`–`H4` or `S1`–`S4`)
  are refused with an explanation instead of importing and never connecting.

## 0.5.2 — 11 October 2026

Full notes: [docs/RELEASE_NOTES_0.5.2_RU.md](docs/RELEASE_NOTES_0.5.2_RU.md) (Russian).

### Security

- **Only local paths from launcher records and the registry are touched.** SvoRay runs elevated,
  and some launcher records sit in folders any user can write to. A planted `\\host\share` path
  would have made it open a network share and hand that host the user's NTLM credentials. Game
  discovery, final-path resolution and the server-routing geo files now accept only fully
  qualified paths on a local drive. Found by CodeQL.

### Added

- **A permanent download link**: every release also carries `SvoRay-setup.exe`, so
  <https://github.com/ValenokMC/SvoRay/releases/latest/download/SvoRay-setup.exe> always downloads
  the latest installer.

## 0.5.1 — 11 October 2026

Full notes: [docs/RELEASE_NOTES_0.5.1_RU.md](docs/RELEASE_NOTES_0.5.1_RU.md) (Russian).

The same program as 0.5.0 under a new version number, released so that 0.5.0 has something to
update to: it checks SvoRay's own update path end to end — the footer button, the confirmation,
the download, the SHA-256 check, the silent install and the restart.

## 0.5.0 — 10 October 2026

Full notes: [docs/RELEASE_NOTES_0.5.0_RU.md](docs/RELEASE_NOTES_0.5.0_RU.md) (Russian).

### Added

- **Game mode.** One switch on the main screen sends everything started from game folders past
  the tunnel while Discord, the browser and the rest stay on it. Steam libraries are found through
  the registry and `libraryfolders.vdf` on any drive; Epic, Battle.net (uninstall entries and
  `product.db`), EA app, Rockstar, GOG, Ubisoft, Riot on any drive, Lesta / Wargaming Game Center,
  HoYoPlay, Xbox game roots (`.GamingRoot`), Roblox, Easy Anti-Cheat and BattlEye are found from
  each launcher's own records, and folders can be added by hand in the routing window. Folders are
  matched by their final path, so junctions work, and anything as wide as a drive root or Program
  Files is refused from every source. It covers UDP game traffic too and can be switched
  mid-connection.
- **Rules from the server.** The routing profile a subscription sends in the Happ format — the
  same one Happ and INCY apply on the phone — now applies on Windows: block, proxy and direct
  groups in the server's order, after the user's own list. Its geo files are downloaded next to
  the stock ones and reached through `ext:`; a category a file lacks is left out instead of
  stopping Xray from starting. A switch in the routing window turns it off.
- **Several subscriptions.** The server row gains ↻ (refresh every subscription), Add (another
  subscription or a single server), Replace (swap the selected server's source) and … (remove a
  subscription or a single server, with a themed confirmation). The selector lists the servers of
  every subscription and names the subscription when there is more than one, from the
  `profile-title` header or the link's host. The same link added twice creates no duplicate, and
  servers added on their own no longer belong to whichever subscription was current.
- **Traffic left on the subscription** under the server row, from the selected server's
  `Subscription-Userinfo`, highlighted once 90 % of a quota is used.
- **SvoRay updates itself** from its GitHub releases: a daily check and one on demand, stable
  releases only, versions compared as numbers. The installer and `SHA256SUMS.txt` are taken only
  from that release's assets and the installer runs only when its SHA-256 matches; the system proxy
  is cleared and the core stopped first, the installer runs `/SILENT` and starts the new version.
  v2rayN's own self-update, which would have installed v2rayN, is disabled.

### Changed

- **A new look.** Graphite surfaces with one mint accent, a single connect button with distinct
  connecting and error states, a server row with the delay inside it, settings-style rows for
  game mode and routing, and a full-width Proxy | TUN switch whose halves each carry an "i" that
  explains that mode on hover or keyboard focus; confirmations and the tray menu use the same
  dark style instead of Windows' light dialogs. New application and tray icons: a ring, with tray states that differ by
  shape — off, connecting, on, game mode and error. The routing window and advanced mode's accent follow the same palette.
- **TUN is the default mode.** New installations start in TUN, and installations upgraded from
  0.4.x are switched to it once; a mode chosen after that is kept.
- **Smooth rendering.** SvoRay draws on the GPU by default (v2rayN's software-only default made
  the window stutter), existing installations are switched once, animations run at the
  monitor's refresh rate instead of WPF's 60 fps cap, and the large blurs and shadows are gone.

### Fixed

- **Nothing that goes direct worked in TUN mode** — Steam, local sites, games in game mode, the
  core's own DNS — wherever IPv4 forwarding was on for the physical adapter (software that shares
  the connection with a virtual network turns it on, e.g. the Codex sandbox's `vgate0`). Windows
  then ignores the interface binding the core relies on to send direct traffic past its own TUN.
  SvoRay now turns forwarding off on that adapter while TUN is up (active store only, re-checked
  every 20 s, recorded so a crash is undone at the next start) and back on afterwards. The same
  cause made the core hold ~16,000 UDP sockets, nearly every dynamic port, for up to ten minutes.
  As a safeguard, the core's own traffic coming back through its TUN is also dropped.
- Picking a server of another subscription mid-connection kept the previous subscription's rules
  and the game folders found at connect until the next reconnect.

- A failure while the main window initialises is now logged with its cause. Before, it vanished
  and left the server list empty; it also left the certificate policy without its config, so
  every subscription download fell back to a path that drops response headers. The certificate
  policy now reads the app config on its own, and exception logs keep the full inner-exception
  chain.

## 0.4.0 — 3 August 2026

Full notes: [docs/RELEASE_NOTES_0.4.0_RU.md](docs/RELEASE_NOTES_0.4.0_RU.md) (Russian).

### Added

- **Russian and English simple interfaces.** Every label, status, error, tray caption and domain
  routing message specific to SvoRay now comes from paired resources. A compact RU/EN selector in
  the header remembers the choice and says explicitly that the app must be restarted before it
  takes effect. A new installation starts in the Windows UI language when it is supported, with
  English as the fallback.
- **A support action that follows the subscription.** The simple profile card always has a
  **Support** button. When the subscription server supplies `Support-Url`, SvoRay remembers it;
  otherwise the button opens the project's GitHub Issues page.

### Changed

- Subscription downloads can retain response headers without changing the existing body-only API
  used by geo files and update checks. The support link is stored as a nullable column on the
  subscription record; sqlite-net adds it to existing databases without rebuilding them.
- Provider support links are treated as untrusted input. Only absolute HTTP, HTTPS and Telegram
  links up to 2,048 characters are accepted, and a link is opened only after an explicit click.

### Fixed

- The simple screen no longer stays partly Russian when the application culture is English. The
  routing window, dynamic connection messages, error paths, title and tray now use the same
  culture as the rest of the application.

## 0.3.1 — 3 August 2026

Full notes: [docs/RELEASE_NOTES_0.3.1_RU.md](docs/RELEASE_NOTES_0.3.1_RU.md) (Russian).

### Fixed

- **Off now means off on the server.** With the switch off, the core kept running: in proxy mode
  only the Windows proxy setting was removed, and merely launching the app started the core and
  probed the tunnel. Connections opened before the switch went off stayed open through it, and the
  app kept using its proxy port for subscription and geo updates, so the account stayed listed as
  online on the server panel — and traffic was still counted — while the app showed a disconnected
  VPN. Disconnecting now stops the core, and nothing that asks for a reload — startup, a different
  profile, a routing or DNS change, an imported subscription — starts it again while the switch is
  off.

### Changed

- In advanced mode, clearing the system proxy with the tunnel down is now the disconnected state
  and stops the core, matching what the tray on/off already switched between. **Do not change** and
  **PAC** are unaffected: both keep the core running for use through the local proxy port by hand.

## 0.3.0 — 2 August 2026

Full notes: [docs/RELEASE_NOTES_0.3.0_RU.md](docs/RELEASE_NOTES_0.3.0_RU.md) (Russian).

### Added

- **Connection mode selector on the simple screen: proxy or TUN.** TUN behaves as before; proxy
  mode sets the Windows system proxy instead, so applications that honour it go through the VPN
  and the rest stay direct. The choice is remembered between runs, and switching it on a live
  connection takes the old mode down through its own switch before bringing the new one up.
- **Domain routing.** A **Маршрутизация** window holds a list of domains and decides how it is
  applied: everything through the VPN except the list, or only the list through the VPN.
  `example.com` covers its subdomains, and pasted URLs, ports and `*.` prefixes are reduced to
  the same host. A whole list can be pasted at once in any separator shape, and a **Набор для
  РФ** button fills in the sites that commonly refuse a foreign address - state services, banks,
  Yandex, VK, marketplaces, operators - together with the static hosts they load their images
  from. The button also pulls the community-maintained list from
  [itdoginfo/allow-domains](https://github.com/itdoginfo/allow-domains) and merges it on top, so
  it works offline and gets fresher entries when it can reach the network. SvoRay generates its
  own routing profile and rebuilds it on every connect, which also makes DNS follow the traffic:
  a domain routed direct is resolved by the direct DNS server rather than through the tunnel.
- **A connection check that works while connected.** The check button used to be available only
  while disconnected. With the VPN up it now probes the running tunnel through the core's own
  proxy port and reports the exit country and the delay - the question an IP-check site is
  usually opened for, answered without leaving the app and without trusting the browser's proxy
  settings.

### Changed

- **The simple screen is a phone-shaped window** — 420×780 by default, 360×560 minimum. Advanced
  mode keeps its desktop size, and each mode remembers its own size for the session.
- The card scrolls instead of clipping, the header is compact, and the advanced-mode button is
  now an icon.

### Fixed

- At the default window size the bottom of the card could be cut off with no way to scroll to it.
- After a subscription update the refresh button relabelled itself with a longer caption that no
  longer fit.

## 0.2.0 — 1 August 2026

Full notes: [docs/RELEASE_NOTES_0.2.0_RU.md](docs/RELEASE_NOTES_0.2.0_RU.md) (Russian).

### Added

- One dynamic block on the main screen: the import form is replaced by a profile selector once a
  profile exists.
- Latency check measured through the proxy itself rather than by a bare TCP handshake.
- Tray icons that differ by shape, not only by colour, and a compact tray menu.
- A single downloadable installer built with Inno Setup 6, plus `SHA256SUMS.txt`.

### Changed

- Explicit connection-state model (off / connecting / on / error). `On` is reported only when the
  core process actually came up.
- Settings, subscriptions, profiles and logs moved to `%LOCALAPPDATA%\SvoRay`; data from 0.1.x
  next to the executable is migrated once on first launch.
- The profile selector shows the profile name only — never the server address or port.

### Fixed

- With more profiles than the tray menu limit the selector stayed empty.
- Subscription payloads no longer reach the log files, and profile links stay out of the
  on-screen notice stream.
