using System.Windows.Controls;
using System.Windows.Threading;

namespace v2rayN.Views.SvoRay;

/// <summary>
/// The Log section (plan 2.8). The core log does what v2rayN's MsgView did: a regex filter, copy
/// all, clear, auto-refresh, scrolling to the end and the same context menu. For experts, while
/// sing-box runs (MainWindowViewModel.ShowClashUI), the Connections and Proxies tabs show what
/// v2rayN's Clash views showed, on the same view models.
/// </summary>
/// <remarks>
/// The log's lines do not come through MsgViewModel.ShowMsgInteraction, which reaches a view only
/// while it is activated and shares one queue with the classic interface's MsgView: the page is
/// hidden most of the time and missed what came in meanwhile. MsgViewModel keeps the latest lines
/// in its History (SvoRayLogBuffer) all the time; while the log is on screen this page takes the
/// new ones once a second, as MsgView did, and it draws nothing while it is hidden.
/// The Clash view models poll sing-box only while activated. v2rayN's views activated them while
/// they were on screen, and this page does the same for the tab it shows, and only while shown.
/// </remarks>
public partial class LogPage
{
    private MainWindowViewModel? _main;
    private IDisposable? _activation;
    private bool _shown;

    /// <summary>While the log is on screen: takes the new lines, once a second as MsgView did.</summary>
    private readonly DispatcherTimer _logTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    /// <summary>The History sequence number of the next line the box has not got yet.</summary>
    private long _logNext;

    /// <summary>Lines in the box; past twice the History's size the box is filled anew from it.</summary>
    private int _logLines;

    public LogPage()
    {
        InitializeComponent();
        fldFilter.Options = Global.PresetMsgFilters;
        fldFilter.Hint = ResUI.MsgFilterTitle;

        _logTimer.Tick += (_, _) => PullLog();
        togAutoRefresh.Checked += (_, _) => PullLog();

        btnCopyAll.Click += (_, _) => CopyAll();
        menuCopyAll.Click += (_, _) => CopyAll();
        btnClear.Click += (_, _) => ClearMsg();
        menuClear.Click += (_, _) => ClearMsg();
        menuSelectAll.Click += (_, _) =>
        {
            txtMsg.Focus();
            txtMsg.SelectAll();
        };
        menuCopy.Click += (_, _) => WindowsUtils.SetClipboardData(txtMsg.SelectedText.TrimEx());

        rdoTabLog.Checked += (_, _) => ShowTab();
        rdoTabConnections.Checked += (_, _) => ShowTab();
        rdoTabProxies.Checked += (_, _) => ShowTab();
        lstProxyDetails.MouseDoubleClick += async (_, _) =>
        {
            if (_main?.ClashProxiesViewModel is { } proxies)
            {
                await proxies.SetActiveProxy();
            }
        };
        SvoRayExpertMode.Current.PropertyChanged += (_, _) => Dispatcher.BeginInvoke(UpdateTabs);
    }

    protected internal override void OnShown()
    {
        if (_main is null && (Shell as ISvoRayAppActions)?.MainViewModel is { } main)
        {
            _main = main;
            pnlLog.DataContext = main.MsgViewModel;
            pnlConnections.DataContext = main.ClashConnectionsViewModel;
            pnlProxies.DataContext = main.ClashProxiesViewModel;
            main.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MainWindowViewModel.ShowClashUI))
                {
                    Dispatcher.BeginInvoke(UpdateTabs);
                }
            };
            main.ClashConnectionsViewModel.ConnectionItems.CollectionChanged += (_, _) => ShowNoConnections();
        }
        _shown = true;
        UpdateTabs();
        ShowTab();
    }

    protected internal override void OnHidden()
    {
        _shown = false;
        Deactivate();
    }

    /// <summary>The tabs are there for experts while sing-box runs; otherwise only the log is.</summary>
    private void UpdateTabs()
    {
        var expert = SvoRayExpertMode.Current.IsOn;
        var clash = _main?.ShowClashUI == true;
        bdTabs.Visibility = expert && clash ? Visibility.Visible : Visibility.Collapsed;
        txtSingboxOnly.Visibility = expert && !clash ? Visibility.Visible : Visibility.Collapsed;
        if (!(expert && clash) && rdoTabLog.IsChecked != true)
        {
            rdoTabLog.IsChecked = true;
        }
    }

    private void ShowTab()
    {
        var connections = rdoTabConnections.IsChecked == true;
        var proxies = rdoTabProxies.IsChecked == true;
        pnlLog.Visibility = !connections && !proxies ? Visibility.Visible : Visibility.Collapsed;
        pnlConnections.Visibility = connections ? Visibility.Visible : Visibility.Collapsed;
        pnlProxies.Visibility = proxies ? Visibility.Visible : Visibility.Collapsed;

        Deactivate();
        if (!_shown || _main is not { } main)
        {
            return;
        }

        if (connections)
        {
            _activation = main.ClashConnectionsViewModel.Activator.Activate();
            ShowNoConnections();
        }
        else if (proxies)
        {
            _activation = main.ClashProxiesViewModel.Activator.Activate();
            _ = main.ClashProxiesViewModel.ProxiesReload();
        }
        else
        {
            PullLog();
            _logTimer.Start();
        }
    }

    private void Deactivate()
    {
        _activation?.Dispose();
        _activation = null;
        _logTimer.Stop();
    }

    #region Log

    /// <summary>
    /// Adds the lines the box has not got yet. As MsgView: nothing while "Update" is off or the
    /// window is in the tray, and the end is followed if asked. When lines were missed because the
    /// History dropped them, or the box has grown to twice its size, the box shows the History anew.
    /// </summary>
    private void PullLog()
    {
        if (!_shown || pnlLog.Visibility != Visibility.Visible || _main is not { } main
            || !main.MsgViewModel.AutoRefresh || !AppManager.Instance.ShowInTaskbar)
        {
            return;
        }

        var history = main.MsgViewModel.History;
        var read = history.ReadFrom(_logNext);
        if (!read.Reset && read.Lines == 0)
        {
            return;
        }
        if (!read.Reset && _logLines + read.Lines > history.Capacity * 2)
        {
            read = history.ReadAll();
        }

        _logNext = read.Next;
        if (read.Reset)
        {
            txtMsg.Text = read.Text;
            _logLines = read.Lines;
        }
        else
        {
            txtMsg.AppendText(read.Text);
            _logLines += read.Lines;
        }
        if (togScrollToEnd.IsChecked != false)
        {
            txtMsg.ScrollToEnd();
        }
    }

    /// <summary>Empties the box and the History behind it, so the lines do not come back on the next showing.</summary>
    private void ClearMsg()
    {
        if (_main is { } main)
        {
            var history = main.MsgViewModel.History;
            history.Clear();
            _logNext = history.End;
        }
        txtMsg.Clear();
        txtMsg.AppendText("----- Message cleared -----\n");
        _logLines = 1;
    }

    private void CopyAll()
    {
        WindowsUtils.SetClipboardData(txtMsg.Text);
        Shell?.ShowStatus(ResUI.SvoRayLogCopied, false);
    }

    #endregion Log

    #region Connections

    private void ShowNoConnections()
    {
        txtNoConnections.Visibility = lstConnections.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The cross on a row: that row becomes the selection, which is what v2rayN's "close" acts on.</summary>
    private async void BtnCloseConnection_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ClashConnectionModel row } || _main is not { } main)
        {
            return;
        }
        var connections = main.ClashConnectionsViewModel;
        connections.SelectedSource = row;
        await connections.ClashConnectionClose(false);
    }

    #endregion Connections
}
