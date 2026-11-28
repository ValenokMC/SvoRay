namespace v2rayN.Base;

public class WindowBase<TViewModel> : ReactiveWindow<TViewModel> where TViewModel : class
{
    public WindowBase()
    {
        Loaded += OnLoaded;
    }

    protected virtual void OnLoaded(object? sender, RoutedEventArgs e)
    {
        try
        {
            var sizeItem = ConfigHandler.GetWindowSizeItem(AppManager.Instance.Config, GetType().Name);
            if (sizeItem == null)
            {
                return;
            }

            Width = Math.Min(sizeItem.Width, SystemParameters.WorkArea.Width);
            Height = Math.Min(sizeItem.Height, SystemParameters.WorkArea.Height);

            Left = SystemParameters.WorkArea.Left + ((SystemParameters.WorkArea.Width - Width) / 2);
            Top = SystemParameters.WorkArea.Top + ((SystemParameters.WorkArea.Height - Height) / 2);
        }
        catch { }
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);

        try
        {
            if (NormalSize() is { } size)
            {
                ConfigHandler.SaveWindowSizeItem(AppManager.Instance.Config, GetType().Name, size.Width, size.Height);
            }
        }
        catch { }
    }

    /// <summary>
    /// The size the window has in the normal state, or returns to from a minimised or maximised
    /// one; null when there is none. Width and Height of a minimised window measure the taskbar
    /// stub (about 160x28), and saved as the window's size they brought it back that small.
    /// </summary>
    protected Size? NormalSize()
    {
        if (WindowState == WindowState.Normal)
        {
            return new Size(Width, Height);
        }
        var restore = RestoreBounds;
        return restore.IsEmpty || restore.Width <= 0 || restore.Height <= 0 ? null : restore.Size;
    }
}
