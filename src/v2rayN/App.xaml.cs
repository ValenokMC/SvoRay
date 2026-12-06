using v2rayN.Manager;
using v2rayN.Views;

namespace v2rayN;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App
{
    public static EventWaitHandle ProgramStarted;

    /// <summary>Started by the logon task: stay in the tray and connect.</summary>
    public static bool StartedAtLogon { get; private set; }

    /// <summary>
    /// Started by the update watcher because the installer did not start SvoRay: the installer's
    /// exit code (<see cref="SvoRayUpdateRelaunch.InstallerExitArg"/>). Null on any other start.
    /// </summary>
    public static int? UpdateInstallerExit { get; private set; }

    public App()
    {
        DispatcherUnhandledException += App_DispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
        TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;
    }

    /// <summary>
    /// Open only one process
    /// </summary>
    /// <param name="e"></param>
    protected override void OnStartup(StartupEventArgs e)
    {
        // SvoRay: before anything is started, drop the variables that could redirect WebView2 or
        // load code into a child process (SvoRayProcessEnvironment).
        var scrubbed = SvoRayProcessEnvironment.ScrubCurrentProcess();

        var exePathKey = Utils.GetMd5(Utils.GetExePath());

        var rebootas = e.Args.Any(t => t == Global.RebootAs);
        StartedAtLogon = e.Args.Any(t => string.Equals(t, Global.AutoStartArg, StringComparison.OrdinalIgnoreCase));
        UpdateInstallerExit = SvoRayUpdateRelaunch.ParseInstallerExit(e.Args);
        // SvoRay: one copy for the whole computer, not one per logon session (a second user
        // would start a second copy that fights the first over the cores and the kill switch).
        bool bCreatedNew;
        try
        {
            ProgramStarted = new EventWaitHandle(false, EventResetMode.AutoReset, SvoRayInstance.GlobalName(exePathKey), out bCreatedNew);
        }
        catch (UnauthorizedAccessException)
        {
            // Another user's copy made it and this account may not open it: SvoRay is running.
            Environment.Exit(0);
            return;
        }
        if (!rebootas && !bCreatedNew)
        {
            // Started by the update watcher while SvoRay is already back: nothing to do, and no
            // window to pop up in front of the user.
            if (UpdateInstallerExit is null)
            {
                ProgramStarted.Set();
            }
            Environment.Exit(0);
            return;
        }

        if (!AppManager.Instance.InitApp())
        {
            UI.Show($"Loading GUI configuration file is abnormal,please restart the application{Environment.NewLine}加载GUI配置文件异常,请重启应用");
            Environment.Exit(0);
            return;
        }
        if (scrubbed.Count > 0)
        {
            // The names only: values may hold paths of this machine.
            Logging.SaveLog($"SvoRay: ignored inherited environment variables: {string.Join(", ", scrubbed)}");
        }

        SvoRayMeteredProvider.Install();

        SvoRayDisplay.UseMonitorFrameRate();

        AppManager.Instance.WindowDialog = new WindowDialog();

        AppManager.Instance.InitComponents();

        RxAppBuilder.CreateReactiveUIBuilder()
            .WithWpf()
            .BuildApp();

        base.OnStartup(e);

        var mainWindowViewModel = new MainWindowViewModel();
        var viewFor = SimpleViewLocator.Instance.ResolveView(mainWindowViewModel);
        viewFor!.ViewModel = mainWindowViewModel;

        var mainWindow = (MainWindow)viewFor;
        mainWindow.Show();
        MainWindow = mainWindow;

        // A FreeTurn connection needs the user (no VK call link yet): show its
        // section on the "Bypassing blocks" page.
        SvoRayFreeTurnManager.SetupRequested
            .AsObservable()
            .ObserveOn(RxSchedulers.MainThreadScheduler)
            .Subscribe(indexId =>
            {
                SvoRayFreeTurnPanel.Request(indexId);
                mainWindow.ShowHideWindow(true);
                mainWindow.Navigate(Views.SvoRay.SvoRayPageKey.Bypass);
            });
    }

    private void App_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Logging.SaveLog("App_DispatcherUnhandledException", e.Exception);
        e.Handled = true;
    }

    private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject != null)
        {
            Logging.SaveLog("CurrentDomain_UnhandledException", (Exception)e.ExceptionObject);
        }
    }

    private void TaskScheduler_UnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        Logging.SaveLog("TaskScheduler_UnobservedTaskException", e.Exception);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Logging.SaveLog("OnExit");
        base.OnExit(e);
        Process.GetCurrentProcess().Kill();
    }
}
