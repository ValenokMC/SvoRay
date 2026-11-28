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
       the panel that slides in from the right, ShowStatus for a short notice.
    4. A settings page edits a copy and reports it with SetHasChanges(true). While the page is
       shown and has changes, the shell shows the sticky bar "Unsaved changes - Discard / Save";
       Save calls SaveChangesAsync (return false to keep the bar, for example when a value is
       invalid), Discard calls DiscardChangesAsync. Both are expected to SetHasChanges(false) when
       they succeed; the shell does not guess.
    5. Which setting is basic, which is for experts and which SvoRay rewrites on connect (shown
       read-only, "set by SvoRay") comes from ServiceLib's SvoRaySettingsCatalog; the "for experts"
       switch itself is SvoRayExpertMode.Current.
*/

/// <summary>What the window offers the page it shows. See the page contract above.</summary>
public interface ISvoRayShell
{
    /// <summary>Shows another section, as if the user had picked it in the navigation.</summary>
    void Navigate(SvoRayPageKey key);

    /// <summary>
    /// Slides a panel in from the right over the page, inside the window, with a title and a close
    /// button. Esc, the close button or a click beside the panel close it; <paramref name="closed"/>
    /// runs once it is gone. Showing another editor replaces the open one.
    /// </summary>
    void ShowEditor(string title, FrameworkElement content, Action? closed = null);

    /// <summary>Closes the editor panel, if one is open.</summary>
    void CloseEditor();

    /// <summary>A short notice at the bottom of the window, the same one the home screen uses.</summary>
    void ShowStatus(string message, bool isError);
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
        // Every hint on a page uses the theme card, as on the home screen.
        if (Application.Current?.TryFindResource("SvoRay.ToolTip") is Style toolTip)
        {
            Resources[typeof(ToolTip)] = new Style(typeof(ToolTip), toolTip);
        }
    }

    /// <summary>The window that shows the page; set before the first <see cref="OnShown"/>.</summary>
    public ISvoRayShell? Shell { get; internal set; }

    /// <summary>Whether the page holds edits that are not saved yet.</summary>
    public bool HasChanges { get; private set; }

    /// <summary>Raised when <see cref="HasChanges"/> changes; the shell shows or hides the save bar.</summary>
    public event EventHandler? HasChangesChanged;

    /// <summary>Reports whether the page holds unsaved edits.</summary>
    protected void SetHasChanges(bool hasChanges)
    {
        if (HasChanges == hasChanges)
        {
            return;
        }
        HasChanges = hasChanges;
        HasChangesChanged?.Invoke(this, EventArgs.Empty);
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
    /// </summary>
    protected internal virtual Task<bool> SaveChangesAsync() => Task.FromResult(true);

    /// <summary>"Discard" on the save bar: puts the page back to the saved values.</summary>
    protected internal virtual Task DiscardChangesAsync() => Task.CompletedTask;
}
