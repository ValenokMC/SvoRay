using System.Collections.ObjectModel;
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

    /// <summary>Lines in the list (repeats counted); past twice the History's size the list is filled anew from it.</summary>
    private int _logLines;

    /// <summary>The rows the list shows, the newest last.</summary>
    private ObservableCollection<SvoRayLogRow> _rows = [];

    private ScrollViewer? _logScroll;

    public LogPage()
    {
        InitializeComponent();
        fldFilter.Options = Global.PresetMsgFilters;
        fldFilter.Hint = ResUI.MsgFilterTitle;
        lstMsg.ItemsSource = _rows;

        _logTimer.Tick += (_, _) => PullLog();
        togAutoRefresh.Checked += (_, _) => PullLog();

        btnCopyAll.Click += (_, _) => CopyAll();
        menuCopyAll.Click += (_, _) => CopyAll();
        btnClear.Click += (_, _) => ClearMsg();
        menuClear.Click += (_, _) => ClearMsg();
        menuSelectAll.Click += (_, _) =>
        {
            lstMsg.Focus();
            lstMsg.SelectAll();
        };
        menuCopy.Click += (_, _) => CopySelected();
        lstMsg.CommandBindings.Add(new CommandBinding(ApplicationCommands.Copy, (_, _) => CopySelected()));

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
    /// Adds the lines the list has not got yet. As MsgView: nothing while "Update" is off or the
    /// window is in the tray, and the end is followed if asked. When lines were missed because the
    /// History dropped them, or the list has grown to twice its size, the list shows the History anew.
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
        if (!read.Reset && read.Count == 0)
        {
            return;
        }

        _logNext = read.Next;
        if (read.Reset)
        {
            // Lines were missed (the page was hidden, or more came in a second than the History
            // holds): what the list had does not go on into what comes now, so it starts over,
            // with a new collection rather than a thousand Add notifications.
            var rows = new List<SvoRayLogRow>();
            AddLines(rows, read.Lines);
            _rows = new ObservableCollection<SvoRayLogRow>(rows);
            lstMsg.ItemsSource = _rows;
            _logLines = read.Count;
        }
        else
        {
            AddLines(_rows, read.Lines);
            _logLines += read.Count;
            TrimRows(history.Capacity);
        }
        if (togScrollToEnd.IsChecked != false)
        {
            ScrollToEnd();
        }
    }

    /// <summary>
    /// Drops the oldest rows past the History's size, from the list itself: the selection and the
    /// place being read stay. When the end is not followed, the first row in view keeps its place.
    /// </summary>
    private void TrimRows(int capacity)
    {
        if (_logLines <= capacity)
        {
            return;
        }

        var anchorTop = 0.0;
        var anchor = togScrollToEnd.IsChecked != false ? null : FirstRowInView(out anchorTop);
        var count = 0;
        var lines = 0;
        while (count < _rows.Count - 1 && _logLines - lines > capacity)
        {
            lines += _rows[count].Count;
            count++;
        }
        for (var i = 0; i < count; i++)
        {
            _rows.RemoveAt(0);
        }
        _logLines -= lines;

        if (anchor is not null && LogScroll() is { } scroll && _rows.Contains(anchor))
        {
            lstMsg.UpdateLayout();
            if (lstMsg.ItemContainerGenerator.ContainerFromItem(anchor) is not FrameworkElement row)
            {
                lstMsg.ScrollIntoView(anchor);
                lstMsg.UpdateLayout();
                row = (FrameworkElement)lstMsg.ItemContainerGenerator.ContainerFromItem(anchor);
            }
            if (row is not null)
            {
                var top = row.TranslatePoint(new Point(0, 0), scroll).Y;
                scroll.ScrollToVerticalOffset(scroll.VerticalOffset + top - anchorTop);
            }
        }
    }

    /// <summary>The topmost row the list shows, and where its top is in the view.</summary>
    private SvoRayLogRow? FirstRowInView(out double top)
    {
        top = 0;
        if (LogScroll() is not { } scroll)
        {
            return null;
        }
        SvoRayLogRow? first = null;
        foreach (var item in _rows)
        {
            if (lstMsg.ItemContainerGenerator.ContainerFromItem(item) is not FrameworkElement row || !row.IsVisible)
            {
                if (first is not null)
                {
                    break;
                }
                continue;
            }
            var y = row.TranslatePoint(new Point(0, 0), scroll).Y;
            if (y + row.ActualHeight > 0)
            {
                top = y;
                return item;
            }
            first = item;
        }
        return null;
    }

    /// <summary>A line that says the same as the row before it adds to that row's count instead.</summary>
    private static void AddLines(IList<SvoRayLogRow> rows, IEnumerable<string> lines)
    {
        var today = DateTime.Now;
        foreach (var raw in lines)
        {
            var line = SvoRayLogLine.Parse(raw, today);
            if (rows.Count > 0 && line.Repeats(rows[^1].Line))
            {
                rows[^1].Add(line);
            }
            else
            {
                rows.Add(new SvoRayLogRow(line));
            }
        }
    }

    private void ScrollToEnd()
    {
        if (LogScroll() is not { } scroll)
        {
            return;
        }
        scroll.ScrollToEnd();
        // Once the new rows are measured as well: the first showing comes before any layout.
        Dispatcher.BeginInvoke(scroll.ScrollToEnd, DispatcherPriority.Loaded);
    }

    /// <summary>
    /// The list's scroll viewer, its template applied if need be. Rows are measured as they come
    /// into view, so the height of the whole list keeps changing for a while after a jump to the
    /// end: while "Scroll to the end" is on and the view was at the end, it stays there.
    /// </summary>
    private ScrollViewer? LogScroll()
    {
        if (_logScroll is null)
        {
            lstMsg.ApplyTemplate();
            _logScroll = lstMsg.Template.FindName("PART_Scroll", lstMsg) as ScrollViewer;
            if (_logScroll is { } scroll)
            {
                scroll.ScrollChanged += (_, e) =>
                {
                    var wasAtEnd = e.VerticalOffset - e.VerticalChange + e.ViewportHeight >= e.ExtentHeight - e.ExtentHeightChange - 2;
                    if (e.ExtentHeightChange != 0 && wasAtEnd && togScrollToEnd.IsChecked != false)
                    {
                        scroll.ScrollToEnd();
                    }
                };
            }
        }
        return _logScroll;
    }

    /// <summary>Empties the list and the History behind it, so the lines do not come back on the next showing.</summary>
    private void ClearMsg()
    {
        if (_main is { } main)
        {
            _logNext = main.MsgViewModel.History.Clear();
        }
        _rows.Clear();
        _rows.Add(new SvoRayLogRow(SvoRayLogLine.Parse("----- Message cleared -----", DateTime.Now)));
        _logLines = 1;
    }

    /// <summary>The lines as the core wrote them, full date and all, not the short form the rows show.</summary>
    private static string RawText(IEnumerable<SvoRayLogRow> rows)
        => string.Concat(rows.SelectMany(row => row.Raws).Select(raw => raw + Environment.NewLine));

    private void CopyAll()
    {
        WindowsUtils.SetClipboardData(RawText(_rows));
        Shell?.ShowStatus(ResUI.SvoRayLogCopied, false);
    }

    private void CopySelected()
    {
        if (lstMsg.SelectedItems.Count == 0)
        {
            return;
        }
        // In the list's order, not the order they were picked in.
        var selected = lstMsg.SelectedItems.OfType<SvoRayLogRow>().ToHashSet();
        WindowsUtils.SetClipboardData(RawText(_rows.Where(selected.Contains)).TrimEx());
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

/// <summary>
/// A row of the Log: one line in its short form, or several identical lines in a row shown once
/// with "×N" (the time is the latest one's). The lines as they came are kept for copying.
/// </summary>
public sealed class SvoRayLogRow : INotifyPropertyChanged
{
    private readonly List<string> _raws = [];

    public SvoRayLogRow(SvoRayLogLine line)
    {
        Line = line;
        _raws.Add(line.Raw);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The latest of the lines.</summary>
    public SvoRayLogLine Line { get; private set; }

    public string Time => Line.Time;

    /// <summary>Before the message: the date of a line from another day, otherwise nothing.</summary>
    public string DateText => Line.Date.Length > 0 ? Line.Date + " " : string.Empty;

    public string Message => Line.Message;

    public ESvoRayLogKind Kind => Line.Kind;

    public int Count => _raws.Count;

    /// <summary>After the message: "  ×N" for a line that came N times in a row, otherwise nothing.</summary>
    public string CountText => Count > 1 ? $"  ×{Count}" : string.Empty;

    public IReadOnlyList<string> Raws => _raws;

    /// <summary>One more of the same line.</summary>
    public void Add(SvoRayLogLine line)
    {
        Line = line;
        _raws.Add(line.Raw);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Time)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DateText)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CountText)));
    }
}
