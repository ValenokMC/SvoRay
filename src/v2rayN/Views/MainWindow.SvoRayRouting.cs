using v2rayN.Views.SvoRay;

namespace v2rayN.Views;

/// <summary>
/// The Routing page's way into the window (ISvoRayRoutingHost): the save path the routing window
/// of the simple screen used to run, now run by the page's save bar.
/// </summary>
public partial class MainWindow : ISvoRayRoutingHost
{
    bool ISvoRayRoutingHost.HasServerRouting => _hasServerRouting;

    async Task ISvoRayRoutingHost.ApplyRoutingAsync(bool reloadCore)
    {
        await SvoRayRoutingHandler.ApplyAsync(_config);
        if (await ConfigHandler.SaveConfig(_config) != 0)
        {
            throw new IOException("The config file could not be written.");
        }
        await ViewModel.StatusBarViewModel.RefreshRoutingsMenu();
        UpdateRoutingSummary();

        // The core reads the routing profile at startup only, so a live connection has to be
        // rebuilt for the new list to mean anything.
        if (reloadCore && _lastConnectionState is not ESvoRayConnectionState.Off)
        {
            ShowStatus(ResUI.SvoRayApplyingRouting, false);
            await ViewModel.Reload();
        }
    }

    async Task ISvoRayRoutingHost.RoutingSetsChangedAsync(bool affectsCore)
    {
        // As v2rayN does when its routing window closes: puts the built-in sets back if none is left.
        await ConfigHandler.InitBuiltinRouting(_config);
        await ViewModel.StatusBarViewModel.RefreshRoutingsMenu();
        if (affectsCore && _lastConnectionState is not ESvoRayConnectionState.Off)
        {
            ShowStatus(ResUI.SvoRayApplyingRouting, false);
            await ViewModel.Reload();
        }
    }
}
