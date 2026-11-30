using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using MaterialDesignThemes.Wpf;
using v2rayN.Views.SvoRay;

namespace v2rayN.Views;

/// <summary>
/// The window as a shell: the navigation on the left and one section at a time on the right.
/// The navigation is a 56 px icon rail; its menu button slides a 220 px panel with the section
/// names out over the page, which is dimmed but not laid out again. A click beside the panel,
/// Esc or picking a section puts it back. In a window wide enough the panel can be pinned
/// beside the page instead (SvoRayItem.NavigationPinned); a narrower window falls back to the
/// rail. The window never changes its own size (SvoRayWindowLayout).
/// </summary>
/// <remarks>
/// The sections and the contract a page follows are in Views/SvoRay (SvoRayPages, SvoRayPage).
/// Home is the simple screen of SimplePanel and Classic the old v2rayN interface of AdvancedPanel;
/// both are still driven by the rest of MainWindow.
/// </remarks>
public partial class MainWindow : ISvoRayShell
{
    private const double NavRailWidth = 56;
    private const double NavPanelWidth = 220;

    /// <summary>The rounded top-left corner of the page sheet; PageFrame's CornerRadius in MainWindow.xaml.</summary>
    private const double PageCornerRadius = 10;
    private const double EditorWidth = 400;
    private const double ScrimOpacity = 0.32;
    private static readonly Duration SlideDuration = new(TimeSpan.FromMilliseconds(150));

    private IReadOnlyList<SvoRayPageInfo> _pages = [];
    private readonly Dictionary<SvoRayPageKey, SvoRayPage> _pageInstances = [];
    private readonly Dictionary<SvoRayPageKey, (RadioButton Rail, RadioButton Panel)> _navItems = [];
    private SvoRayPageKey _currentPage = SvoRayPageKey.Home;

    /// <summary>The SvoRay page on screen; null for home and the classic interface.</summary>
    private SvoRayPage? _shownPage;

    /// <summary>The panel stands beside the page (pinned in a wide window).</summary>
    private bool _navDocked;

    /// <summary>The panel is slid out over the page.</summary>
    private bool _navOpen;

    private bool _editorOpen;
    private Action? _editorClosed;
    private Func<bool>? _editorCanClose;
    private bool _savingPage;
    private DispatcherTimer? _toastTimer;

    /// <summary>Counts the notices shown, so a fade-out that ends after a newer notice leaves it be.</summary>
    private int _toastVersion;

    private void InitShell(string displayVersion)
    {
        txtNavVersion.Text = string.Format(ResUI.SvoRayNavVersion, displayVersion);
        Toast.MouseLeftButtonDown += Toast_MouseLeftButtonDown;
        TitleBar.SizeChanged += (_, _) =>
        {
            if (Toast.Visibility == Visibility.Visible)
            {
                PlaceToast();
            }
        };
        // Text in the shell without a size of its own follows the font size setting like the rest.
        SvoRayTextScale.Apply(ShellRoot, SystemFonts.MessageFontSize);
        // The classic screens keep v2rayN's own sizing (StdFontSize) and the window's default text.
        AdvancedPanel.SetValue(System.Windows.Documents.TextElement.FontSizeProperty, SystemFonts.MessageFontSize);

        _pages = SvoRayPages.Create();
        foreach (var page in _pages)
        {
            var items = CreateNavItems(page);
            _navItems[page.Key] = items;
            (page.Placement == SvoRayNavPlacement.Top ? navRailTop : navRailBottom).Children.Add(items.Rail);
            (page.Placement == SvoRayNavPlacement.Top ? navDrawerTop : navDrawerBottom).Children.Add(items.Panel);
        }

        btnNavMenu.Click += (_, _) => OpenNav();
        btnClassicBack.Click += (_, _) => Navigate(SvoRayPageKey.Home);
        btnNavClose.Click += (_, _) => CloseNav();
        togNavPin.Click += TogNavPin_Click;
        NavScrim.MouseLeftButtonDown += (_, _) => CloseNav();
        EditorScrim.MouseLeftButtonDown += (_, _) => TryCloseEditor();
        btnCloseEditor.Click += (_, _) => TryCloseEditor();
        btnSaveChanges.Click += BtnSaveChanges_Click;
        btnDiscardChanges.Click += BtnDiscardChanges_Click;
        SizeChanged += (_, _) => UpdateNavMode();
        PageArea.SizeChanged += (_, _) =>
        {
            FitEditorWidth();
            ClipPageArea();
        };
        // Bubbling, not Preview: an open selector or a text field gets Esc first.
        KeyDown += Shell_KeyDown;

        UpdateNavMode();
        UpdateNavStatus(ESvoRayConnectionState.Off);
        InitNavUpdate();
        SelectNavItems(SvoRayPageKey.Home);
    }

    #region Window

    /// <summary>
    /// Gives the window its one shape: the size the user left it at, or the default, within the
    /// minimum and the work area (SvoRayWindowLayout, where this is tested).
    /// </summary>
    private void ApplyWindowBounds()
    {
        var work = SystemParameters.WorkArea;
        var saved = ConfigHandler.GetWindowSizeItem(_config, SvoRayWindowLayout.SizeKey);
        var bounds = SvoRayWindowLayout.For(saved?.Width, saved?.Height,
            work.Left, work.Top, work.Width, work.Height);

        MinWidth = bounds.MinWidth;
        MinHeight = bounds.MinHeight;
        Width = bounds.Width;
        Height = bounds.Height;
        Left = bounds.Left;
        Top = bounds.Top;
    }

    /// <summary>Remembers the window's normal size for the section shown: SvoRay's or the classic one.</summary>
    private void RememberWindowSize()
    {
        if (NormalSize() is { } size)
        {
            var key = _currentPage == SvoRayPageKey.Classic ? SvoRayWindowLayout.ClassicSizeKey : SvoRayWindowLayout.SizeKey;
            ConfigHandler.SaveWindowSizeItem(_config, key, size.Width, size.Height);
        }
    }

    /// <summary>
    /// Entering the classic section widens the window to the classic size, leaving it brings back
    /// SvoRay's, each as the user last left it. A maximised window stays as it is.
    /// </summary>
    private void ResizeForSection(SvoRayPageKey from, SvoRayPageKey to)
    {
        var classic = to == SvoRayPageKey.Classic;
        if (classic == (from == SvoRayPageKey.Classic) || WindowState != WindowState.Normal || !IsLoaded)
        {
            return;
        }

        RememberWindowSize();
        var work = SystemParameters.WorkArea;
        var saved = ConfigHandler.GetWindowSizeItem(_config, classic ? SvoRayWindowLayout.ClassicSizeKey : SvoRayWindowLayout.SizeKey);
        var bounds = SvoRayWindowLayout.For(saved?.Width, saved?.Height, work.Left, work.Top, work.Width, work.Height,
            classic ? SvoRayWindowLayout.ClassicDefaultWidth : SvoRayWindowLayout.DefaultWidth,
            classic ? SvoRayWindowLayout.ClassicDefaultHeight : SvoRayWindowLayout.DefaultHeight);
        var (left, top) = SvoRayWindowLayout.KeepOnScreen(Left, Top, bounds.Width, bounds.Height,
            work.Left, work.Top, work.Width, work.Height);
        Width = bounds.Width;
        Height = bounds.Height;
        Left = left;
        Top = top;
    }

    #endregion Window

    #region Navigation

    private (RadioButton Rail, RadioButton Panel) CreateNavItems(SvoRayPageInfo page)
    {
        var rail = new RadioButton
        {
            GroupName = "SvoRayNavRail",
            Style = (Style)FindResource("SvoRay.NavRailItem"),
            Content = NavIcon(page.Icon),
            ToolTip = page.Title
        };
        AutomationProperties.SetName(rail, page.Title);
        ToolTipService.SetPlacement(rail, PlacementMode.Right);
        rail.Click += (_, _) => Navigate(page.Key);

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(NavIcon(page.Icon));
        row.Children.Add(new TextBlock
        {
            Margin = new Thickness(14, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Text = page.Title,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        var panel = new RadioButton
        {
            GroupName = "SvoRayNavPanel",
            Style = (Style)FindResource("SvoRay.NavItem"),
            Content = row
        };
        AutomationProperties.SetName(panel, page.Title);
        panel.Click += (_, _) => Navigate(page.Key);

        return (rail, panel);
    }

    private static PackIcon NavIcon(PackIconKind kind) => new()
    {
        Kind = kind,
        Width = 20,
        Height = 20,
        VerticalAlignment = VerticalAlignment.Center
    };

    /// <inheritdoc />
    public void Navigate(SvoRayPageKey key)
    {
        if (key != _currentPage)
        {
            // An editor with edits may ask to stay; then so does the section.
            if (!TryCloseEditor())
            {
                SelectNavItems(_currentPage);
                CloseNav();
                return;
            }
            ShowSection(key);
        }
        SelectNavItems(key);
        // Picking a section, the current one included, puts the slid-out panel back.
        CloseNav();
    }

    private void ShowSection(SvoRayPageKey key)
    {
        var info = _pages.First(page => page.Key == key);
        CloseEditor();

        if (_shownPage is { } previous)
        {
            previous.HasChangesChanged -= ShownPage_HasChangesChanged;
            previous.OnHidden();
        }

        SvoRayPage? page = null;
        if (info.Create is { } create)
        {
            if (!_pageInstances.TryGetValue(key, out page))
            {
                page = create();
                page.Shell = this;
                _pageInstances[key] = page;
            }
        }

        ResizeForSection(_currentPage, key);
        SimplePanel.Visibility = key == SvoRayPageKey.Home ? Visibility.Visible : Visibility.Collapsed;
        AdvancedPanel.Visibility = key == SvoRayPageKey.Classic ? Visibility.Visible : Visibility.Collapsed;
        SvoRayPageHost.Content = page;
        SvoRayPageHost.Visibility = page is null ? Visibility.Collapsed : Visibility.Visible;

        _currentPage = key;
        _shownPage = page;
        if (page is not null)
        {
            page.HasChangesChanged += ShownPage_HasChangesChanged;
            page.Show();
        }
        UpdateSaveBar();
    }

    private void SelectNavItems(SvoRayPageKey key)
    {
        foreach (var (itemKey, items) in _navItems)
        {
            items.Rail.IsChecked = itemKey == key;
            items.Panel.IsChecked = itemKey == key;
        }
    }

    /// <summary>
    /// Docks the panel or turns it back into the rail as the window width and the pin allow, and
    /// offers the pin only where docking is possible. Runs on every resize; it changes nothing
    /// while the mode stays the same, so a slid-out panel stays out.
    /// </summary>
    private void UpdateNavMode()
    {
        var pinned = _config.SvoRayItem.NavigationPinned;
        togNavPin.Visibility = SvoRayWindowLayout.CanDockNavigation(ActualWidth) ? Visibility.Visible : Visibility.Collapsed;
        togNavPin.IsChecked = pinned;
        icoNavPin.Kind = pinned ? PackIconKind.Pin : PackIconKind.PinOutline;
        var pinText = pinned ? ResUI.SvoRayNavUnpin : ResUI.SvoRayNavPin;
        togNavPin.ToolTip = pinText;
        AutomationProperties.SetName(togNavPin, pinText);

        var docked = SvoRayWindowLayout.IsNavigationDocked(pinned, ActualWidth);
        if (docked == _navDocked)
        {
            return;
        }

        var focusInNav = NavDrawer.IsKeyboardFocusWithin || NavRail.IsKeyboardFocusWithin;
        _navDocked = docked;
        _navOpen = false;
        Stop(NavDrawerSlide, TranslateTransform.XProperty, 0);
        Stop(NavScrim, OpacityProperty, 0);
        NavScrim.Visibility = Visibility.Collapsed;

        // While it lies over the page (the XAML default, Cycle), Tab stays inside the panel;
        // docked beside the page it is part of the window's ordinary tab order.
        KeyboardNavigation.SetTabNavigation(NavDrawer, docked ? KeyboardNavigationMode.Continue : KeyboardNavigationMode.Cycle);
        if (docked)
        {
            colNavigation.Width = new GridLength(NavPanelWidth);
            NavRail.Visibility = Visibility.Collapsed;
            NavDrawer.Visibility = Visibility.Visible;
            btnNavClose.Visibility = Visibility.Collapsed;
            // Docked, the panel is part of the frame and the page sheet draws the edge between them.
            NavDrawer.BorderThickness = new Thickness(0);
            NavDrawerCorner.Opacity = 0;
        }
        else
        {
            colNavigation.Width = new GridLength(NavRailWidth);
            NavRail.Visibility = Visibility.Visible;
            NavDrawer.Visibility = Visibility.Collapsed;
            btnNavClose.Visibility = Visibility.Visible;
            NavDrawer.BorderThickness = new Thickness(0, 0, 1, 0);
            // Over the page, the panel covers the sheet's corner; NavDrawerCorner rounds it again.
            NavDrawerCorner.Opacity = 1;
        }

        if (focusInNav)
        {
            (docked ? _navItems[_currentPage].Panel : _navItems[_currentPage].Rail).Focus();
        }
    }

    private async void TogNavPin_Click(object sender, RoutedEventArgs e)
    {
        _config.SvoRayItem.NavigationPinned = togNavPin.IsChecked == true;
        UpdateNavMode();
        try
        {
            await ConfigHandler.SaveConfig(_config);
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay navigation pin", ex);
        }
    }

    private void OpenNav()
    {
        if (_navDocked || _navOpen)
        {
            return;
        }

        var from = NavDrawer.Visibility == Visibility.Visible ? NavDrawerSlide.X : -NavPanelWidth;
        _navOpen = true;
        NavDrawer.Visibility = Visibility.Visible;
        NavScrim.Visibility = Visibility.Visible;
        NavScrim.IsHitTestVisible = true;
        Slide(NavDrawerSlide, TranslateTransform.XProperty, from, 0);
        Slide(NavScrim, OpacityProperty, NavScrim.Opacity, ScrimOpacity);
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (_navOpen)
            {
                _navItems[_currentPage].Panel.Focus();
            }
        });
    }

    private void CloseNav()
    {
        if (_navDocked || !_navOpen)
        {
            return;
        }

        _navOpen = false;
        // The keyboard user lands where the panel came from, not on nothing.
        if (NavDrawer.IsKeyboardFocusWithin)
        {
            _navItems[_currentPage].Rail.Focus();
        }
        NavScrim.IsHitTestVisible = false;
        Slide(NavDrawerSlide, TranslateTransform.XProperty, NavDrawerSlide.X, -NavPanelWidth, () =>
        {
            if (!_navOpen && !_navDocked)
            {
                NavDrawer.Visibility = Visibility.Collapsed;
                NavScrim.Visibility = Visibility.Collapsed;
            }
        });
        Slide(NavScrim, OpacityProperty, NavScrim.Opacity, 0);
    }

    private void UpdateNavStatus(ESvoRayConnectionState state)
    {
        var (brush, text) = state switch
        {
            ESvoRayConnectionState.On => (SvoRayPalette.Accent, ResUI.SvoRayVpnOn),
            ESvoRayConnectionState.Connecting => (SvoRayPalette.Warning, ResUI.SvoRayConnecting),
            ESvoRayConnectionState.Error => (SvoRayPalette.Danger, ResUI.SvoRayConnectionError),
            _ => (SvoRayPalette.TextMuted, ResUI.SvoRayVpnOff)
        };
        dotRailStatus.Fill = brush;
        dotDrawerStatus.Fill = brush;
        txtNavStatus.Text = text;
        bdRailStatus.ToolTip = text;
        AutomationProperties.SetName(bdRailStatus, text);
    }

    private void Shell_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || e.Handled)
        {
            return;
        }
        // The panel slides out over an open editor, so it is the one on top and goes first. The
        // editor is not closed when the panel opens: it may hold edits.
        if (_navOpen)
        {
            CloseNav();
            e.Handled = true;
        }
        else if (_editorOpen)
        {
            TryCloseEditor();
            e.Handled = true;
        }
    }

    #endregion Navigation

    #region Editor panel

    /// <inheritdoc />
    public void ShowEditor(string title, FrameworkElement content, Action? closed = null, Func<bool>? canClose = null)
    {
        if (_editorOpen)
        {
            var replaced = _editorClosed;
            _editorClosed = null;
            replaced?.Invoke();
        }

        CloseNav();
        txtEditorTitle.Text = title;
        EditorContent.Content = content;
        _editorClosed = closed;
        _editorCanClose = canClose;
        FitEditorWidth();

        var from = EditorLayer.Visibility == Visibility.Visible ? EditorSlide.X : EditorPanel.Width;
        _editorOpen = true;
        EditorLayer.Visibility = Visibility.Visible;
        EditorScrim.IsHitTestVisible = true;
        Slide(EditorSlide, TranslateTransform.XProperty, from, 0);
        Slide(EditorScrim, OpacityProperty, EditorScrim.Opacity, ScrimOpacity);
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (_editorOpen)
            {
                EditorPanel.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            }
        });
    }

    /// <inheritdoc />
    public void CloseEditor()
    {
        if (!_editorOpen)
        {
            return;
        }

        _editorOpen = false;
        _editorCanClose = null;
        EditorScrim.IsHitTestVisible = false;
        Slide(EditorSlide, TranslateTransform.XProperty, EditorSlide.X, EditorPanel.Width, () =>
        {
            if (!_editorOpen)
            {
                EditorLayer.Visibility = Visibility.Collapsed;
                EditorContent.Content = null;
            }
        });
        Slide(EditorScrim, OpacityProperty, EditorScrim.Opacity, 0);

        var closed = _editorClosed;
        _editorClosed = null;
        closed?.Invoke();
    }

    /// <summary>
    /// Closes the panel the way the user does (Esc, the close button, a click beside it, another
    /// section): first asks the panel's canClose, if it gave one. Returns whether it is closed.
    /// </summary>
    private bool TryCloseEditor()
    {
        if (!_editorOpen)
        {
            return true;
        }
        if (_editorCanClose is { } canClose && !canClose())
        {
            return false;
        }
        CloseEditor();
        return true;
    }

    /// <summary>The panel takes 400 px, or the whole page where the page is narrower.</summary>
    private void FitEditorWidth()
    {
        if (PageArea.ActualWidth > 0)
        {
            EditorPanel.Width = Math.Min(EditorWidth, PageArea.ActualWidth);
        }
    }

    #endregion Editor panel

    #region Save bar

    private void ShownPage_HasChangesChanged(object? sender, EventArgs e) => UpdateSaveBar();

    private void UpdateSaveBar()
    {
        SaveBar.Visibility = _shownPage?.HasChanges == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void BtnSaveChanges_Click(object sender, RoutedEventArgs e)
    {
        await RunSaveBarActionAsync(async page =>
        {
            if (!await page.SaveChangesAsync())
            {
                return;
            }
            ShowStatus(ResUI.SvoRayChangesSaved, false);
        });
    }

    private async void BtnDiscardChanges_Click(object sender, RoutedEventArgs e)
    {
        await RunSaveBarActionAsync(page => page.DiscardChangesAsync());
    }

    private async Task RunSaveBarActionAsync(Func<SvoRayPage, Task> action)
    {
        if (_shownPage is not { } page || _savingPage)
        {
            return;
        }

        _savingPage = true;
        btnSaveChanges.IsEnabled = btnDiscardChanges.IsEnabled = false;
        try
        {
            await action(page);
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay page save bar", ex);
            ShowStatus(ResUI.SvoRayChangesSaveFailed, true);
        }
        finally
        {
            _savingPage = false;
            btnSaveChanges.IsEnabled = btnDiscardChanges.IsEnabled = true;
            UpdateSaveBar();
        }
    }

    /// <inheritdoc />
    public async Task SettingsSavedAsync(bool reloadsCore)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }
        // As after v2rayN's settings windows (MainWindowViewModel.OptionSettingAsync), except that
        // the reload waits for the VPN to be on, like the game mode switch on the home screen.
        await viewModel.StatusBarViewModel.InboundDisplayStatus();
        if (reloadsCore && _lastConnectionState is not ESvoRayConnectionState.Off)
        {
            await viewModel.Reload();
        }
    }

    #endregion Save bar

    #region Status

    /// <inheritdoc />
    public void ShowStatus(string message, bool isError) => ShowNotice(message, SvoRayNotice.KindOf(message, isError));

    /// <inheritdoc />
    public void ShowNotice(string message, ESvoRayNoticeKind kind)
    {
        if (message.IsNullOrEmpty())
        {
            return;
        }

        var (surface, color, icon) = kind switch
        {
            ESvoRayNoticeKind.Error => (SvoRayPalette.DangerSurface, SvoRayPalette.Danger, PackIconKind.AlertCircleOutline),
            ESvoRayNoticeKind.Warning => (SvoRayPalette.WarningSurface, SvoRayPalette.Warning, PackIconKind.AlertOutline),
            ESvoRayNoticeKind.Info => (SvoRayPalette.SurfaceHover, SvoRayPalette.TextSecondary, PackIconKind.InformationOutline),
            _ => (SvoRayPalette.AccentSurface, SvoRayPalette.Accent, PackIconKind.Check),
        };
        ToastBadge.Background = surface;
        ToastIcon.Foreground = color;
        ToastIcon.Kind = icon;
        txtToast.Text = message;

        _toastVersion++;
        // A notice that replaces one on screen only swaps its text; a new one drops in from above
        // while the window's title makes room for it.
        var shown = Toast.Visibility == Visibility.Visible;
        Toast.Visibility = Visibility.Visible;
        PlaceToast();
        Slide(Toast, OpacityProperty, shown ? Toast.Opacity : 0, 1);
        Slide(ToastShift, TranslateTransform.YProperty, shown ? ToastShift.Y : -6, 0);
        Slide(TitleText, OpacityProperty, TitleText.Opacity, 0);

        _toastTimer ??= new DispatcherTimer();
        _toastTimer.Tick -= ToastTimer_Tick;
        _toastTimer.Tick += ToastTimer_Tick;
        _toastTimer.Stop();
        _toastTimer.Interval = SvoRayNotice.DurationOf(kind, message);
        _toastTimer.Start();

        if (UIElementAutomationPeer.FromElement(txtToast) is { } peer)
        {
            peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }

    /// <summary>The toast's margin on each side when centred: the three caption buttons and a gap.</summary>
    private const double ToastSideMargin = 148;

    /// <summary>The toast's margin on the left when it is too long to stay centred.</summary>
    private const double ToastLeftMargin = 10;

    /// <summary>
    /// Centres the toast on the window when its whole text fits between equal margins; otherwise
    /// lets it take the free space on the left as well, next to the caption buttons, and trims
    /// only what still does not fit (SvoRayNotice.PillFitsCentred). Again when the window resizes.
    /// </summary>
    private void PlaceToast()
    {
        Toast.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var pill = Toast.DesiredSize.Width - Toast.Margin.Left - Toast.Margin.Right;
        var centred = SvoRayNotice.PillFitsCentred(TitleBar.ActualWidth, pill, ToastSideMargin);
        Toast.HorizontalAlignment = centred ? HorizontalAlignment.Center : HorizontalAlignment.Right;
        Toast.Margin = centred ? new Thickness(ToastSideMargin, 0, ToastSideMargin, 0) : new Thickness(ToastLeftMargin, 0, ToastSideMargin, 0);

        // A trimmed notice can be read whole in a tooltip. Only then does the pill take the mouse
        // (and pass a drag or a double click on to the window); otherwise clicks go through it to
        // the title bar as before.
        var trimmed = SvoRayNotice.PillTrimmed(TitleBar.ActualWidth, pill, ToastSideMargin, ToastLeftMargin);
        Toast.IsHitTestVisible = trimmed;
        WindowChrome.SetIsHitTestVisibleInChrome(Toast, trimmed);
        Toast.ToolTip = trimmed ? txtToast.Text : null;
    }

    /// <summary>The trimmed toast takes the mouse for its tooltip; the title bar still drags and maximises by it.</summary>
    private void Toast_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }
        else
        {
            DragMove();
        }
        e.Handled = true;
    }

    private void ToastTimer_Tick(object? sender, EventArgs e) => HideToast();

    private void HideToast()
    {
        _toastTimer?.Stop();
        var version = _toastVersion;
        Slide(ToastShift, TranslateTransform.YProperty, ToastShift.Y, -4);
        Slide(TitleText, OpacityProperty, TitleText.Opacity, 1);
        Slide(Toast, OpacityProperty, Toast.Opacity, 0, () =>
        {
            if (version == _toastVersion)
            {
                Toast.Visibility = Visibility.Collapsed;
            }
        });
    }

    #endregion Status

    #region Frame

    /// <summary>
    /// Clips the page sheet to its rounded top-left corner, the same shape PageFrame draws, so
    /// nothing a page paints there squares the corner off.
    /// </summary>
    private void ClipPageArea()
    {
        var width = PageArea.ActualWidth;
        var height = PageArea.ActualHeight;
        if (width <= PageCornerRadius || height <= PageCornerRadius)
        {
            PageArea.Clip = null;
            return;
        }

        var shape = new StreamGeometry();
        using (var context = shape.Open())
        {
            context.BeginFigure(new Point(0, PageCornerRadius), true, true);
            context.ArcTo(new Point(PageCornerRadius, 0), new Size(PageCornerRadius, PageCornerRadius), 0, false, SweepDirection.Clockwise, true, false);
            context.LineTo(new Point(width, 0), true, false);
            context.LineTo(new Point(width, height), true, false);
            context.LineTo(new Point(0, height), true, false);
        }
        shape.Freeze();
        PageArea.Clip = shape;
    }

    #endregion Frame

    #region Animation

    /// <summary>
    /// Slides a transform or fades an element; both are composited, nothing is laid out again.
    /// Instant when Windows has client-area animations turned off.
    /// </summary>
    private static void Slide(IAnimatable target, DependencyProperty property, double from, double to, Action? completed = null)
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            Stop(target, property, to);
            completed?.Invoke();
            return;
        }

        var animation = new DoubleAnimation(from, to, SlideDuration)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        if (completed is not null)
        {
            animation.Completed += (_, _) => completed();
        }
        target.BeginAnimation(property, animation);
    }

    /// <summary>Drops a running or held animation and leaves the property at a value.</summary>
    private static void Stop(IAnimatable target, DependencyProperty property, double value)
    {
        target.BeginAnimation(property, null);
        ((DependencyObject)target).SetValue(property, value);
    }

    #endregion Animation
}
