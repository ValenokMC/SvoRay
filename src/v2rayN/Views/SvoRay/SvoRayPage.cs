using System.Windows.Controls;
using System.Windows.Media;

namespace v2rayN.Views.SvoRay;

/*
    The page contract of SvoRay's one window.

    The window (MainWindow) is a shell: a navigation on the left, one page at a time on the right.
    A section is added like this:

    1. Its page is a XAML file of its own under Views/SvoRay (ServersPage.xaml and so on) whose
       root element is <svoray:SvoRayPage>. A page edits only its own files; the shared building
       blocks (page column, setting group, switch row, value row, read-only row, the collapsible
       "for experts" group) are styles in Resources/SvoRayPages.xaml.
    2. It is listed once in SvoRayPages.Create (key, icon, title, top or bottom of the navigation,
       factory). The shell builds both the icon rail and the wide panel from that list, creates the
       page on its first showing and keeps the instance for the rest of the session, so a page
       keeps its state, unsaved edits included, while the user looks at another section.
    3. The shell calls OnShown each time the page comes up and OnHidden when another one replaces
       it. Shell gives the page the window's services: Navigate to another section, ShowEditor for
       the panel that slides in from the right (with an optional canClose for a panel holding
       edits, asked before Esc, the close button, a click beside it or another section close it),
       ShowStatus for a short notice.
    4. While the page is shown and has unsaved changes (HasChanges), the shell shows the sticky
       bar "Unsaved changes - Discard / Save". Save calls SaveChangesAsync (return false to keep
       the bar, for example when a value is invalid), Discard calls DiscardChangesAsync.
    5. Config settings: a page does not use v2rayN's OptionSettingViewModel or DNSSettingViewModel
       for them (they save every field they loaded, so two long-lived pages would undo each other).
       It calls BindSettings once with the catalog keys it shows and binds its controls to the
       returned SvoRaySettingsBinder (Settings[Inbound.LocalPort]). From then on the base class does
       the rest: each showing reads the live config (the user's unsaved changes stay), the changed
       state drives the save bar, Save writes back only the changed fields, saves the config and
       reloads a running connection when a changed field needs it, Discard puts the values back.
       The binder only converts types; anything about the value itself (a port within 1-65535, an
       address that parses) is the page's to check: it overrides SaveChangesAsync, checks, shows
       what is wrong and returns false, or returns base.SaveChangesAsync(). With several binders the
       base writes them all, saves the config once and reloads at most once.
       State of its own (not a config field) is reported with SetHasChanges and saved by the page's
       own override; the save bar shows when either has changes.
    6. Which setting is basic, which is for experts and which SvoRay rewrites on connect (shown
       read-only, "set by SvoRay") comes from ServiceLib's SvoRaySettingsCatalog; a key must be
       listed there before a page binds it. The "for experts" switch itself is
       SvoRayExpertMode.Current.
*/

/// <summary>What the window offers the page it shows. See the page contract above.</summary>
public interface ISvoRayShell
{
    /// <summary>Shows another section, as if the user had picked it in the navigation.</summary>
    void Navigate(SvoRayPageKey key);

    /// <summary>
    /// Slides a panel in from the right over the page, inside the window, with a title and a close
    /// button. Esc, the close button, a click beside the panel or picking another section close it;
    /// <paramref name="closed"/> runs once it is gone. Showing another editor replaces the open one.
    /// </summary>
    /// <param name="canClose">
    /// Optional: asked before the user closes the panel in one of those ways, for a panel that may
    /// hold edits (ask "close without saving?" and return the answer). False keeps the panel, and
    /// keeps the current section. Not asked by <see cref="CloseEditor"/>, which a page calls itself
    /// after a save or its own Cancel.
    /// </param>
    void ShowEditor(string title, FrameworkElement content, Action? closed = null, Func<bool>? canClose = null);

    /// <summary>Closes the editor panel, if one is open, without asking its canClose.</summary>
    void CloseEditor();

    /// <summary>
    /// A short notice: a card at the top of the window that fades out by itself, the same for
    /// every section and the home screen. Not an error: a success, or "under way" when the
    /// message ends in an ellipsis (<see cref="SvoRayNotice.KindOf"/>).
    /// </summary>
    void ShowStatus(string message, bool isError);

    /// <summary>The same notice, of a kind the caller names; for a warning, say.</summary>
    void ShowNotice(string message, ESvoRayNoticeKind kind);

    /// <summary>
    /// What v2rayN's settings windows do after a save: refresh the ports the status shows and, when
    /// <paramref name="reloadsCore"/> and the VPN is on, reload the connection so the core reads the
    /// new values. Called by <see cref="SvoRaySettingsBinder"/>; a page rarely calls it itself.
    /// </summary>
    Task SettingsSavedAsync(bool reloadsCore);
}

/// <summary>
/// The base of every SvoRay page. Gives the page SvoRay's text style and the hooks of the page
/// contract (see the comment at the top of this file).
/// </summary>
public class SvoRayPage : UserControl
{
    public SvoRayPage()
    {
        Focusable = false;
        Background = Brushes.Transparent;
        Foreground = SvoRayPalette.Text;
        SetResourceReference(FontFamilyProperty, "SvoRay.Font");
        // Text without a size of its own takes the window's, scaled like every SvoRay size.
        SvoRayTextScale.Apply(this, SystemFonts.MessageFontSize);
        // Every hint on a page uses the theme card, as on the home screen.
        if (Application.Current?.TryFindResource("SvoRay.ToolTip") is Style toolTip)
        {
            Resources[typeof(ToolTip)] = new Style(typeof(ToolTip), toolTip);
        }
    }

    /// <summary>The window that shows the page; set before the first <see cref="OnShown"/>.</summary>
    public ISvoRayShell? Shell { get; internal set; }

    private readonly List<SvoRaySettingsBinder> _settings = [];
    private bool _ownChanges;

    /// <summary>Whether the page holds edits that are not saved yet.</summary>
    public bool HasChanges { get; private set; }

    /// <summary>Raised when <see cref="HasChanges"/> changes; the shell shows or hides the save bar.</summary>
    public event EventHandler? HasChangesChanged;

    /// <summary>
    /// Reports unsaved state of the page's own, beyond the config fields of
    /// <see cref="BindSettings"/>, which report themselves.
    /// </summary>
    protected void SetHasChanges(bool hasChanges)
    {
        _ownChanges = hasChanges;
        RefreshHasChanges();
    }

    /// <summary>
    /// The config fields the page shows, by catalog key; call once, in the constructor. See point 5
    /// of the page contract above.
    /// </summary>
    protected SvoRaySettingsBinder BindSettings(params string[] keys)
    {
        var binder = new SvoRaySettingsBinder(this, keys);
        _settings.Add(binder);
        return binder;
    }

    internal void RefreshHasChanges()
    {
        var hasChanges = _ownChanges || _settings.Any(binder => binder.HasChanges);
        if (HasChanges == hasChanges)
        {
            return;
        }
        HasChanges = hasChanges;
        HasChangesChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>What the shell runs on every showing: fresh config values, then <see cref="OnShown"/>.</summary>
    internal void Show()
    {
        foreach (var binder in _settings)
        {
            binder.Load();
        }
        OnShown();
    }

    /// <summary>Called each time the page is shown, the first time included.</summary>
    protected internal virtual void OnShown()
    {
    }

    /// <summary>Called when another page replaces this one. Unsaved edits stay.</summary>
    protected internal virtual void OnHidden()
    {
    }

    /// <summary>
    /// "Save" on the save bar. Returns whether the changes were saved; on false the bar stays.
    /// The base saves the fields of <see cref="BindSettings"/>: every binder writes its changed
    /// fields, the config is saved once, and the shell reloads a running connection once if any
    /// written field needs it. When the config file cannot be written, the fields are put back as
    /// they were and an exception tells the shell, which keeps the bar for another try. A page with
    /// state of its own saves that, calls SetHasChanges(false) and returns base.SaveChangesAsync().
    /// </summary>
    protected internal virtual async Task<bool> SaveChangesAsync()
    {
        var results = _settings.Select(binder => binder.Apply()).ToList();
        var written = results.SelectMany(result => result.WrittenKeys).ToList();
        if (written.Count == 0)
        {
            results.ForEach(result => result.Commit());
            return true;
        }

        int saved;
        try
        {
            saved = await ConfigHandler.SaveConfig(AppManager.Instance.Config);
        }
        catch
        {
            UndoAll(results);
            throw;
        }
        if (saved != 0)
        {
            UndoAll(results);
            throw new IOException("The config file could not be written.");
        }

        results.ForEach(result => result.Commit());
        // Written straight into the config, the expert switch would not tell the pages bound to it.
        if (written.Contains(SvoRaySettingsCatalog.KeyOf(nameof(Config.SvoRayItem), nameof(SvoRayItem.ShowExpertSettings))))
        {
            SvoRayExpertMode.Current.Refresh();
        }
        if (Shell is { } shell)
        {
            await shell.SettingsSavedAsync(results.Any(result => result.ReloadsCore));
        }
        return true;
    }

    private static void UndoAll(List<SvoRaySettingsApplyResult> results)
    {
        for (var i = results.Count - 1; i >= 0; i--)
        {
            results[i].Undo();
        }
    }

    /// <summary>
    /// "Discard" on the save bar: puts the page back to the saved values. The base does it for the
    /// fields of <see cref="BindSettings"/>; a page with state of its own resets that too.
    /// </summary>
    protected internal virtual Task DiscardChangesAsync()
    {
        foreach (var binder in _settings)
        {
            binder.Discard();
        }
        return Task.CompletedTask;
    }
}
