# Third-party notices

SvoRay 0.2.0 is a modified distribution of [v2rayN 7.24.4](https://github.com/2dust/v2rayN), Copyright © 2017–2026 2dust and contributors. v2rayN is licensed under GPL-3.0. The complete corresponding source for this build is distributed alongside the binary archive.

The Windows package also contains unmodified runtime components taken from the official v2rayN 7.24.4 Windows x64 distribution:

- the `AmazTool.exe` helper;
- [Xray-core](https://github.com/XTLS/Xray-core) and `wintun.dll`;
- [sing-box](https://github.com/SagerNet/sing-box) and its bundled `LICENSE`;
- routing/geolocation data distributed with v2rayN.

The FreeTurn client `bin\freeturn\freeturn-client.exe` is the unmodified `client-windows-amd64.exe`, renamed, of [free-turn-proxy](https://github.com/hackdiaz-dev/free-turn-proxy) (Happy Bunny License, a permissive MIT-style license); its version and SHA-256 are pinned in `build/cores.json` and its license text is kept next to it as `LICENSE.txt`.

FreeTurn's VK sign-in window uses the [Microsoft Edge WebView2 SDK](https://www.nuget.org/packages/Microsoft.Web.WebView2) (BSD-3-Clause, Copyright © Microsoft Corporation): its managed part is inside `SvoRay.exe`, its loader is `WebView2Loader.dll`, and its license text is kept as `WebView2-LICENSE.txt`. The WebView2 Runtime itself is not shipped; it comes with Windows.

The country flags on the simple screen come from [flag-icons](https://github.com/lipis/flag-icons) 7.2.3 (MIT, Copyright © 2013 Panayiotis Lipiridis), converted to PNG; its license text is kept next to them in `src/v2rayN/Resources/Flags`.

Each component remains under its own upstream license. SvoRay is not an official 2dust, XTLS, SagerNet, Apple, or OpenAI product. The name and glass interface belong to this fork; the networking implementation is inherited from v2rayN and its cores.

No subscription URL, VPN credential, server address, generated core configuration, log, or DNS cache is included in the release archive.
