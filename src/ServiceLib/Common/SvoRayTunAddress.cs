namespace ServiceLib.Common;

/// <summary>
/// The address of the TUN adapter. The default, 172.18.0.1/30, is a range Docker, WSL, Hyper-V
/// and many routers use for their own networks; a TUN adapter inside one of them splits it: the
/// route to the real subnet and the route into the tunnel compete, and part of the local network
/// stops answering. The first candidate that overlaps none of the networks the computer is
/// already on is taken; with no overlap the default stays.
/// </summary>
public static class SvoRayTunAddress
{
    /// <summary>
    /// What is tried, in order: the default first, then the top of the 172.16/12 private block,
    /// which Docker and WSL take from the bottom, then ranges of 10/8 that are seldom used.
    /// </summary>
    public static readonly IReadOnlyList<string> Candidates =
    [
        "172.18.0.1/30",
        "172.31.255.1/30",
        "172.30.255.1/30",
        "172.29.255.1/30",
        "172.28.255.1/30",
        "172.27.255.1/30",
        "172.26.255.1/30",
        "172.25.255.1/30",
        "172.24.255.1/30",
        "172.23.255.1/30",
        "172.22.255.1/30",
        "172.21.255.1/30",
        "172.20.255.1/30",
        "172.19.255.1/30",
        "10.255.255.1/30",
        "10.254.254.1/30",
        "10.253.253.1/30",
    ];

    /// <summary>A network a computer is on: its address and prefix length.</summary>
    public readonly record struct Network(IPAddress Address, int PrefixLength);

    /// <summary>
    /// The address for the adapter: the one the user typed in the advanced settings, if any;
    /// otherwise the first of <see cref="Candidates"/> that overlaps no network of the computer.
    /// </summary>
    public static string Effective(string? userAddress, IReadOnlyCollection<Network> inUse)
    {
        if (!userAddress.IsNullOrEmpty())
        {
            return userAddress!;
        }
        return Pick(Candidates, inUse);
    }

    /// <summary>The first candidate that overlaps none of <paramref name="inUse"/>, else the first candidate.</summary>
    public static string Pick(IReadOnlyList<string> candidates, IReadOnlyCollection<Network> inUse)
    {
        foreach (var candidate in candidates)
        {
            if (TryParse(candidate, out var network) && !inUse.Any(used => Overlaps(network, used)))
            {
                return candidate;
            }
        }
        return candidates[0];
    }

    /// <summary>Whether two IPv4 networks share an address: the shorter prefix contains the other's start.</summary>
    public static bool Overlaps(Network a, Network b)
    {
        if (a.Address.AddressFamily != AddressFamily.InterNetwork || b.Address.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }
        var prefix = Math.Min(Math.Clamp(a.PrefixLength, 0, 32), Math.Clamp(b.PrefixLength, 0, 32));
        return (ToUInt(a.Address) & Mask(prefix)) == (ToUInt(b.Address) & Mask(prefix));
    }

    /// <summary>"172.18.0.1/30" as a network; false for anything else.</summary>
    public static bool TryParse(string text, out Network network)
    {
        network = default;
        var parts = text.Split('/');
        if (parts.Length != 2
            || !IPAddress.TryParse(parts[0], out var address)
            || address.AddressFamily != AddressFamily.InterNetwork
            || !int.TryParse(parts[1], out var prefix)
            || prefix is < 0 or > 32)
        {
            return false;
        }
        network = new Network(address, prefix);
        return true;
    }

    /// <summary>
    /// The networks the computer is on now: every address of an adapter that is up, with its
    /// prefix. The cores' own adapters are left out, or the choice would flip between two
    /// builds of the config - the first one's adapter is in the way of the second's pick.
    /// </summary>
    public static List<Network> ReadNetworksInUse()
    {
        var found = new List<Network>();
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up
                || adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback
                || SvoRayNetworkChange.IsTunnelAdapter(adapter.Name))
            {
                continue;
            }
            foreach (var unicast in adapter.GetIPProperties().UnicastAddresses)
            {
                if (unicast.Address.AddressFamily == AddressFamily.InterNetwork)
                {
                    found.Add(new Network(unicast.Address, unicast.PrefixLength));
                }
            }
        }
        return found;
    }

    /// <summary>
    /// <see cref="Effective"/> for the running computer; the default when its networks cannot be read.
    /// </summary>
    public static string ForThisComputer(string? userAddress)
    {
        if (!userAddress.IsNullOrEmpty())
        {
            return userAddress!;
        }
        try
        {
            var chosen = Pick(Candidates, ReadNetworksInUse());
            if (chosen != Candidates[0])
            {
                Logging.SaveLog($"SvoRay TUN: {Candidates[0]} overlaps a network of this computer, using {chosen}");
            }
            return chosen;
        }
        catch (Exception ex)
        {
            Logging.SaveLog($"SvoRay TUN: could not read the networks, {ex.GetType().Name}");
            return Candidates[0];
        }
    }

    private static uint ToUInt(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
    }

    private static uint Mask(int prefix) => prefix == 0 ? 0 : uint.MaxValue << (32 - prefix);
}
