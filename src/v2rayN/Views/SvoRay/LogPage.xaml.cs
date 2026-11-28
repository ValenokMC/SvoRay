using System.Windows.Controls;

namespace v2rayN.Views.SvoRay;

/// <summary>
/// The Log section (plan 2.8). The core log does what v2rayN's MsgView did: a regex filter, copy
/// all, clear, auto-refresh, scrolling to the end and the same context menu. For experts, while
/// sing-box runs (MainWindowViewModel.ShowClashUI), the Connections and Proxies tabs show what
/// v2rayN's Clash views showed, on the same view models.
/// </summary>
/// <remarks>
/// A view model of ReactiveUI does its work only while activated: MsgViewModel moves the queued
/// lines to the view, the Clash ones poll sing-box. v2rayN's views activated them while they
/// were on screen, and this page does the same for the tab it shows, and only while it is shown.
/// The log's lines reach the view through MsgViewModel.ShowMsgInteraction; the handler
/// registered last answers, so while this page shows the log it gets them, and the window's
/// silent fallback (or the classic interface's MsgView) gets them again once it is hidden.
/// </remarks>
public partial class LogPage
{
    private MainWindowViewModel? _main;
    private IDisposable? _activation;
    private IDisposable? _msgHandler;
    private bool _shown;

    public LogPage()
    {
        InitializeComponent();
        fldFilter.Presets = Global.PresetMsgFilters;
        fldFilter.Hint = ResUI.MsgFilterTitle;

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
            var msg = main.MsgViewModel;
            _msgHandler = msg.ShowMsgInteraction.RegisterHandler(interaction =>
            {
                ShowMsg(interaction.Input);
                interaction.SetOutput(RxVoid.Default);
            });
            _activation = msg.Activator.Activate();
        }
    }

    private void Deactivate()
    {
        _activation?.Dispose();
        _activation = null;
        _msgHandler?.Dispose();
        _msgHandler = null;
    }

    #region Log

    /// <summary>As MsgView: past the view model's limit the box starts over, then follows the end if asked.</summary>
    private void ShowMsg(string msg)
    {
        if (_main is { } main && txtMsg.LineCount > main.MsgViewModel.NumMaxMsg)
        {
            ClearMsg();
        }
        txtMsg.AppendText(msg);
        if (togScrollToEnd.IsChecked != false)
        {
            txtMsg.ScrollToEnd();
        }
    }

    private void ClearMsg()
    {
        txtMsg.Clear();
        txtMsg.AppendText("----- Message cleared -----\n");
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
