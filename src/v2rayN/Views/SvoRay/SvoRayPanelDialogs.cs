namespace v2rayN.Views.SvoRay;

/// <summary>
/// Lets a page reuse a v2rayN view model that opens its own sub-dialogs, without opening a window.
/// v2rayN's view models open a sub-dialog with AppManager.Instance.WindowDialog.ShowDialogAsync
/// and act on its result (RoutingRuleSettingViewModel.RuleEditAsync inserts the new rule on true,
/// for example). This wraps that service once: inside <see cref="Route"/> the page's handler
/// answers instead, typically by showing the editor in the shell's side panel and completing the
/// task when the user confirms or closes it; everywhere else (the classic v2rayN interface) the
/// dialogs open as windows, as before.
/// </summary>
/// <remarks>
/// The route flows with the async call it was set around (AsyncLocal), so a dialog the classic
/// interface opens meanwhile is not taken by the page, and a route ends with its using block
/// without cutting short a call that is still awaiting the panel.
/// </remarks>
public sealed class SvoRayPanelDialogs : IWindowDialog
{
    /// <summary>Answers a dialog request, or returns null to let the window open as usual.</summary>
    public delegate Task<bool>? Handler(object viewModel);

    private static readonly AsyncLocal<Handler?> Current = new();

    private readonly IWindowDialog _inner;

    private SvoRayPanelDialogs(IWindowDialog inner)
    {
        _inner = inner;
    }

    /// <summary>Puts the wrapper in front of the app's dialog service, once.</summary>
    public static void EnsureInstalled()
    {
        var manager = AppManager.Instance;
        if (manager.WindowDialog is not SvoRayPanelDialogs and { } inner)
        {
            manager.WindowDialog = new SvoRayPanelDialogs(inner);
        }
    }

    /// <summary>
    /// Sends the dialogs the calls started inside the using block ask for to the handler. Start
    /// the call inside the block and await it after, or inside: either way the call keeps the route.
    /// </summary>
    public static IDisposable Route(Handler handler)
    {
        EnsureInstalled();
        var previous = Current.Value;
        Current.Value = handler;
        return new Restore(previous);
    }

    public Task<bool> ShowDialogAsync<TViewModel>(TViewModel vm)
        where TViewModel : class
    {
        return Current.Value?.Invoke(vm) ?? _inner.ShowDialogAsync(vm);
    }

    private sealed class Restore(Handler? previous) : IDisposable
    {
        public void Dispose() => Current.Value = previous;
    }
}
