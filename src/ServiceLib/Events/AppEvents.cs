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
}
