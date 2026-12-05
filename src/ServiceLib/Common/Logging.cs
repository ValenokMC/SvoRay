using NLog;
using NLog.Config;
using NLog.Targets;

namespace ServiceLib.Common;

public class Logging
{
    private static readonly Logger _logger1 = LogManager.GetLogger("Log1");
    private static readonly Logger _logger2 = LogManager.GetLogger("Log2");

    public static void Setup()
    {
        LoggingConfiguration config = new();
        FileTarget fileTarget = new();
        config.AddTarget("file", fileTarget);
        fileTarget.Layout = "${longdate}-${level:uppercase=true} ${message}";
        fileTarget.FileName = Utils.GetLogPath("${shortdate}.txt");
        // A runaway log must not fill the disk: past this size the day's file is archived.
        fileTarget.ArchiveAboveSize = 10 * 1024 * 1024;
        fileTarget.MaxArchiveFiles = 5;
        config.LoggingRules.Add(new LoggingRule("*", LogLevel.Debug, fileTarget));
        LogManager.Configuration = config;
    }

    public static void LoggingEnabled(bool enable)
    {
        if (!enable)
        {
            LogManager.SuspendLogging();
        }
    }

    public static void SaveLog(string strContent)
    {
        if (!LogManager.IsLoggingEnabled())
        {
            return;
        }

        // SvoRay: the account name in the user's folders stays out of the log file.
        strContent = SvoRayLogRedact.Paths(strContent);
        _logger1.Info(strContent);
    }

    public static void SaveLog(string strTitle, Exception ex)
    {
        if (!LogManager.IsLoggingEnabled())
        {
            return;
        }

        _logger2.Debug(SvoRayLogRedact.Paths($"{strTitle},{ex.Message}"));
        _logger2.Debug(SvoRayLogRedact.Paths(ex.StackTrace));
        if (ex?.InnerException != null)
        {
            // ToString keeps the whole chain: a XAML failure hides its real cause two levels down.
            _logger2.Error(SvoRayLogRedact.Paths(ex.InnerException.ToString()));
        }
    }
}
