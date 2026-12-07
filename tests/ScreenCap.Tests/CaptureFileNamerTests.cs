using ScreenCap.Core;

namespace ScreenCap.Tests;

public sealed class CaptureFileNamerTests
{
    [Fact]
    public void Uses_timestamp_and_adds_a_suffix_on_collision()
    {
        var existing = new HashSet<string>(StringComparer.Ordinal);
        var timestamp = new DateTime(2026, 12, 7, 13, 5, 42);
        var directory = "/tmp/captures";

        var first = CaptureFileNamer.CreatePath(directory, timestamp, existing.Contains);
        existing.Add(first);
        var second = CaptureFileNamer.CreatePath(directory, timestamp, existing.Contains);

        Assert.Equal("/tmp/captures/ScreenCap_20261207_130542.png", first);
        Assert.Equal("/tmp/captures/ScreenCap_20261207_130542_2.png", second);
    }
}
