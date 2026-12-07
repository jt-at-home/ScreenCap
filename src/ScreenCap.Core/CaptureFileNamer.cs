namespace ScreenCap.Core;

public static class CaptureFileNamer
{
    private const string Prefix = "ScreenCap_";

    public static string CreatePath(string directory, DateTime localTime, Func<string, bool>? fileExists = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        fileExists ??= File.Exists;
        var baseName = $"{Prefix}{localTime:yyyyMMdd_HHmmss}";
        var candidate = Path.Combine(directory, baseName + ".png");

        if (!fileExists(candidate))
        {
            return candidate;
        }

        for (var suffix = 2; suffix < 10_000; suffix++)
        {
            candidate = Path.Combine(directory, $"{baseName}_{suffix}.png");
            if (!fileExists(candidate))
            {
                return candidate;
            }
        }

        throw new IOException("Could not find an unused screenshot file name.");
    }

    public static string CreatePath(string directory) => CreatePath(directory, DateTime.Now);
}
