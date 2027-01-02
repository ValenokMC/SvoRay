namespace ServiceLib.Services;

public enum SvoRayCoreExit { Unknown, WintunStuck }

public static class SvoRayCoreExitClassifier
{
    public static SvoRayCoreExit ClassifyExit(string? recentOutput)
    {
        if (string.IsNullOrWhiteSpace(recentOutput))
        {
            return SvoRayCoreExit.Unknown;
        }

        // Keep the operation and the error on the same line to avoid combining unrelated failures.
        foreach (var line in recentOutput.Split('\n'))
        {
            bool Has(string value) => line.Contains(value, StringComparison.OrdinalIgnoreCase);
            var code = Regex.IsMatch(line, @"\b0x(1f|c00002f0)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (Has("Timed out waiting for device query")
                || (code && (Has("Failed to setup adapter") || Has("problem code: 0x1F")))
                || (Has("create wintun adapter") && (code || Has("timed out")))
                || (Has("configure tun interface") && (code
                    || Has("The system cannot find the file specified")
                    || Has("не удается найти указанный файл")
                    || Has("не удаётся найти указанный файл"))))
            {
                return SvoRayCoreExit.WintunStuck;
            }
        }
        return SvoRayCoreExit.Unknown;
    }
}
