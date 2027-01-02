namespace ServiceLib.Services;

internal readonly record struct WintunServiceStatus(bool Exists, bool IsStopped, uint Win32ExitCode, bool IsMarkedForDeletion);

public enum WintunRecovery { ShowReset, NeedReboot }

internal static class SvoRayWintunResetGate
{
    public static WintunRecovery Evaluate(WintunServiceStatus serviceStatus, bool hasOtherActiveWintunAdapters, int resetAttemptsSoFar)
        => resetAttemptsSoFar == 0 && !hasOtherActiveWintunAdapters
            && serviceStatus is { Exists: true, IsStopped: true, Win32ExitCode: 31, IsMarkedForDeletion: false }
            ? WintunRecovery.ShowReset
            : WintunRecovery.NeedReboot;
}
