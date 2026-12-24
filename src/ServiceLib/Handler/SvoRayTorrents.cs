namespace ServiceLib.Handler;

public static class SvoRayTorrents
{
    // Xray matches executable names case-sensitively on Windows.
    public static IReadOnlyList<string> ProcessNames { get; } =
    [
        "qbittorrent.exe",
        "uTorrent.exe",
        "utweb.exe",
        "BitTorrent.exe",
        "btweb.exe",
        "transmission-qt.exe",
        "transmission-daemon.exe",
        "deluge.exe",
        "deluged.exe",
        "tixati.exe",
        "mediaget.exe",
        "Zona.exe",
        "BiglyBT.exe",
        "Azureus.exe",
        "PicoTorrent.exe",
        "BitComet.exe",
        "BitComet_x64.exe",
        "WebTorrent.exe",
    ];
}
