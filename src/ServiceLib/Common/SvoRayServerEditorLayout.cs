namespace ServiceLib.Common;

/// <summary>The fields of one transport in the server editor.</summary>
public enum ESvoRayTransportFields
{
    Raw,
    Kcp,
    Ws,
    HttpUpgrade,
    Xhttp,
    Grpc
}

/// <summary>
/// Which parts of the server editor a protocol shows and which of its controls are turned off.
/// The editor on the Servers page edits through v2rayN's AddServerViewModel, and this is the same
/// switch AddServerWindow.InitializeData makes, so a protocol gets exactly the fields it had there.
/// </summary>
/// <param name="StreamSecurities">The choices of the TLS selector: none, TLS and, where the protocol has it, Reality.</param>
public sealed record SvoRayServerEditorLayout(
    EConfigType ConfigType,
    bool ShowTransport,
    bool ShowTls,
    bool ShowFinalmask,
    bool CoreTypeEnabled,
    bool FingerprintEnabled,
    bool AlpnEnabled,
    bool AllowInsecureEnabled,
    IReadOnlyList<string> StreamSecurities)
{
    public static SvoRayServerEditorLayout For(EConfigType configType)
    {
        var showTransport = true;
        var showTls = true;
        var showFinalmask = true;
        var coreType = true;
        var fingerprint = true;
        var alpn = true;
        var allowInsecure = true;
        var securities = new List<string> { string.Empty, Global.StreamSecurity };

        switch (configType)
        {
            case EConfigType.VLESS:
            case EConfigType.Trojan:
                securities.Add(Global.StreamSecurityReality);
                break;

            case EConfigType.Hysteria2:
            case EConfigType.MASQUE:
                showTransport = false;
                fingerprint = false;
                alpn = false;
                break;

            case EConfigType.TUIC:
                showTransport = false;
                coreType = false;
                fingerprint = false;
                showFinalmask = false;
                break;

            case EConfigType.WireGuard:
                showTransport = false;
                showTls = false;
                break;

            case EConfigType.Anytls:
                showTransport = false;
                coreType = false;
                showFinalmask = false;
                securities.Add(Global.StreamSecurityReality);
                break;

            case EConfigType.Naive:
                showTransport = false;
                coreType = false;
                showFinalmask = false;
                fingerprint = false;
                alpn = false;
                allowInsecure = false;
                break;
        }

        return new(configType, showTransport, showTls, showFinalmask, coreType, fingerprint, alpn, allowInsecure, securities);
    }

    /// <summary>The fields of the chosen transport; an empty or unknown one is raw, as in v2rayN.</summary>
    public static ESvoRayTransportFields TransportFields(string? network) => network switch
    {
        nameof(ETransport.kcp) => ESvoRayTransportFields.Kcp,
        nameof(ETransport.ws) => ESvoRayTransportFields.Ws,
        nameof(ETransport.httpupgrade) => ESvoRayTransportFields.HttpUpgrade,
        nameof(ETransport.xhttp) => ESvoRayTransportFields.Xhttp,
        nameof(ETransport.grpc) => ESvoRayTransportFields.Grpc,
        _ => ESvoRayTransportFields.Raw,
    };

    /// <summary>Host and path of a raw transport exist only with its HTTP camouflage.</summary>
    public static bool ShowRawHttpFields(string? network, string? rawHeaderType) =>
        TransportFields(network) == ESvoRayTransportFields.Raw && rawHeaderType == Global.RawHeaderHttp;

    /// <summary>The TLS fields for "tls", the Reality fields for "reality", neither without security.</summary>
    public static (bool Tls, bool Reality) SecurityFields(string? streamSecurity) =>
        (streamSecurity == Global.StreamSecurity, streamSecurity == Global.StreamSecurityReality);
}
