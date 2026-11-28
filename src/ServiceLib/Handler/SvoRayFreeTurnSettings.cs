namespace ServiceLib.Handler;

/// <summary>
/// What the FreeTurn panel does with the saved profiles: add one from a link, keep its VK call
/// link, and say in words what its client is doing. The panel itself only shows the results.
/// </summary>
public static class SvoRayFreeTurnSettings
{
    /// <summary>The FreeTurn profiles, by name.</summary>
    public static async Task<List<ProfileItem>> LoadProfilesAsync()
    {
        var profiles = await AppManager.Instance.ProfileItems(string.Empty) ?? [];
        return profiles.Where(SvoRayFreeTurnFmt.IsFreeTurn).OrderBy(p => p.Remarks, StringComparer.CurrentCulture).ToList();
    }

    /// <summary>Adds the profile of a <c>freeturn://</c> link; null with a reason when the link cannot be used.</summary>
    public static async Task<(ProfileItem? Profile, string Message)> ImportAsync(Config config, string? link, string? callLink)
    {
        var item = SvoRayFreeTurnFmt.Resolve(link?.Trim() ?? string.Empty, out var msg);
        if (item is null)
        {
            return (null, msg.IsNullOrEmpty() ? ResUI.SvoRayFreeTurnLinkInvalid : msg);
        }
        var call = callLink?.Trim();
        if (SvoRayFreeTurnLink.IsCallLink(call))
        {
            item.SetProtocolExtra(item.GetProtocolExtra() with { FreeTurnCallLink = call });
        }
        if (await ConfigHandler.AddWireguardServer(config, item) != 0)
        {
            return (null, ResUI.SvoRayFreeTurnNoWireGuard);
        }
        return (item, string.Format(ResUI.SvoRayFreeTurnAdded, item.Remarks));
    }

    /// <summary>
    /// Keeps <paramref name="callLink"/> on the profile. True in <c>Reconnect</c> when the profile
    /// is the one SvoRay connects to, so the running client should start over with the new call.
    /// </summary>
    public static async Task<(bool Saved, bool Reconnect, string Message)> SaveCallLinkAsync(Config config, ProfileItem profile, string? callLink)
    {
        var call = callLink?.Trim();
        if (!SvoRayFreeTurnLink.IsCallLink(call))
        {
            return (false, false, ResUI.SvoRayFreeTurnCallLinkInvalid);
        }
        var current = await AppManager.Instance.GetProfileItem(profile.IndexId) ?? profile;
        if (current.GetProtocolExtra().FreeTurnCallLink == call)
        {
            return (true, false, ResUI.SvoRayFreeTurnSaved);
        }
        current.SetProtocolExtra(current.GetProtocolExtra() with { FreeTurnCallLink = call });
        await SQLiteHelper.Instance.UpdateAsync(current);
        profile.SetProtocolExtra(current.GetProtocolExtra());

        var reconnect = config.IndexId == current.IndexId;
        return (true, reconnect, reconnect ? ResUI.SvoRayFreeTurnSavedReconnect : ResUI.SvoRayFreeTurnSaved);
    }

    /// <summary>The line under the profile: what its client does, or what is still missing.</summary>
    public static string DescribeState(ProfileItem profile, SvoRayFreeTurnStatus? status)
    {
        var link = SvoRayFreeTurnFmt.GetLink(profile);
        if (link is null)
        {
            return ResUI.SvoRayFreeTurnLinkInvalid;
        }
        if (status is null)
        {
            return link.NeedsCallLink && !SvoRayFreeTurnLink.IsCallLink(profile.GetProtocolExtra().FreeTurnCallLink)
                ? ResUI.SvoRayFreeTurnNeedsCallLink
                : ResUI.SvoRayFreeTurnStateIdle;
        }

        var text = status.State switch
        {
            ESvoRayFreeTurnState.Connected => ResUI.SvoRayFreeTurnStateConnected,
            ESvoRayFreeTurnState.WaitingForCaptcha => ResUI.SvoRayFreeTurnStateCaptcha,
            ESvoRayFreeTurnState.Restarting => ResUI.SvoRayFreeTurnStateRestarting,
            _ => ResUI.SvoRayFreeTurnStateStarting,
        };
        if (status.State != ESvoRayFreeTurnState.Connected && status.LastError.IsNotEmpty())
        {
            text += Environment.NewLine + string.Format(ResUI.SvoRayFreeTurnLastError, status.LastError);
        }
        return text;
    }

    /// <summary>The Client ID line, when the link names one; the server lets in only the IDs it lists.</summary>
    public static string? DescribeClientId(ProfileItem profile)
    {
        var id = SvoRayFreeTurnFmt.GetLink(profile)?.ClientId;
        return id.IsNullOrEmpty() ? null : string.Format(ResUI.SvoRayFreeTurnClientId, id);
    }
}
