namespace ServiceLib.Common;

/// <summary>What is wrong with a link typed into "Add subscription", if anything.</summary>
public enum ESvoRaySubscriptionLinkCheck
{
    Ok,
    Empty,

    /// <summary>Not an http(s) address: server links and configs are added on the Servers page.</summary>
    NotALink,

    /// <summary>Plain http to a public host, which the import refuses.</summary>
    Insecure
}

/// <summary>
/// The Subscriptions page's check of a link before it is handed to the home screen's import
/// (MainWindowViewModel.ImportSubscriptionAndRefreshAsync), with the same rules that import
/// applies, so the page can say what is wrong instead of a general "could not import".
/// </summary>
public static class SvoRaySubscriptionLink
{
    public static ESvoRaySubscriptionLinkCheck Check(string? value)
    {
        var text = value.TrimEx();
        if (text.IsNullOrEmpty())
        {
            return ESvoRaySubscriptionLinkCheck.Empty;
        }
        var uri = Utils.TryUri(text);
        if (uri is null || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) || uri.Host.IsNullOrEmpty())
        {
            return ESvoRaySubscriptionLinkCheck.NotALink;
        }
        return uri.Scheme == Uri.UriSchemeHttp && !Utils.IsPrivateNetwork(uri.IdnHost)
            ? ESvoRaySubscriptionLinkCheck.Insecure
            : ESvoRaySubscriptionLinkCheck.Ok;
    }
}
