namespace ServiceLib.Events;

public static class AppEvents
{
    public static readonly EventChannel<RxVoid> AddServerViaClipboardRequested = new();
    public static readonly EventChannel<bool> HasUpdateNotified = new();

    public static readonly EventChannel<ServerSpeedItem> DispatcherStatisticsRequested = new();

    public static readonly EventChannel<string> SendSnackMsgRequested = new();
    public static readonly EventChannel<string> SendMsgViewRequested = new();

    /// <summary>A Windows notification from the tray icon: title and text.</summary>
    public static readonly EventChannel<(string Title, string Text)> TrayNoticeRequested = new();

    public static readonly EventChannel<RxVoid> AppExitRequested = new();
    public static readonly EventChannel<bool> ShutdownRequested = new();

    public static readonly EventChannel<ESysProxyType> SysProxyChangeRequested = new();

    /// <summary>
    /// A subscription's automatic choice of its fastest server went off because one of its
    /// servers was picked by hand; carries the subscription's label (<see cref="SvoRayAutoServer"/>).
    /// </summary>
    public static readonly EventChannel<string> SvoRayAutoServerTurnedOff = new();

    /// <summary>
    /// One line of the running core's output (the main core only: not the pre-socks core, nor the
    /// test cores of a delay test), for <see cref="SvoRayCoreTrouble"/>. Raised on the thread that
    /// reads the core's output.
    /// </summary>
    public static readonly EventChannel<string> SvoRayCoreLineReceived = new();

    /// <summary>
    /// The running core moved its traffic to another server of the automatic failover; the value
    /// is that server's id (<see cref="SvoRayServerInUse"/>). Raised on any thread.
    /// </summary>
    public static readonly EventChannel<string> SvoRayServerInUseChanged = new();
}
