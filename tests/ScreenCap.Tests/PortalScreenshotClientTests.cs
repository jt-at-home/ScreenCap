using ScreenCap.Portal;
using Tmds.DBus.Protocol;

namespace ScreenCap.Tests;

public sealed class PortalScreenshotClientTests
{
    [Fact]
    public async Task Full_screen_capture_reads_the_file_and_deletes_it()
    {
        var path = WriteTemporaryPng();
        var connection = new FakePortalConnection
        {
            ResponseCode = 0
        };
        connection.Results["uri"] = new Uri(path).AbsoluteUri;

        var client = new PortalScreenshotClient(connection);
        await client.InitializeAsync();

        var frame = await client.CaptureFullScreenAsync();

        Assert.Equal(2, frame.Width);
        Assert.Equal(2, frame.Height);
        Assert.Equal(8, frame.Stride);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task A_cancelled_area_request_returns_null()
    {
        var connection = new FakePortalConnection { ResponseCode = 1 };
        var client = new PortalScreenshotClient(connection);
        await client.InitializeAsync();

        var frame = await client.CaptureAreaAsync();

        Assert.Null(frame);
    }

    [Fact]
    public async Task A_cancelled_screen_request_is_reported_as_cancelled()
    {
        var connection = new FakePortalConnection { ResponseCode = 1 };
        var client = new PortalScreenshotClient(connection);
        await client.InitializeAsync();

        var exception = await Assert.ThrowsAsync<PortalException>(
            () => client.CaptureFullScreenAsync());

        Assert.Equal(PortalErrorCode.Cancelled, exception.Code);
    }

    [Fact]
    public async Task A_portal_failure_is_reported()
    {
        var connection = new FakePortalConnection { ResponseCode = 2 };
        var client = new PortalScreenshotClient(connection);
        await client.InitializeAsync();

        var exception = await Assert.ThrowsAsync<PortalException>(
            () => client.CaptureAreaAsync());

        Assert.Equal(PortalErrorCode.Failed, exception.Code);
    }

    [Fact]
    public async Task Version_2_does_not_support_direct_target_selection()
    {
        var connection = new FakePortalConnection { Version = 2 };
        var client = new PortalScreenshotClient(connection);
        await client.InitializeAsync();

        Assert.False(client.SupportsTargetSelection);
    }

    [Fact]
    public async Task Version_3_supports_target_selection_when_area_and_active_window_are_advertised()
    {
        var connection = new FakePortalConnection
        {
            Version = 3,
            AvailableTargets = 1 | 2 | 4 | 8
        };
        var client = new PortalScreenshotClient(connection);
        await client.InitializeAsync();

        Assert.True(client.SupportsTargetSelection);
    }

    [Fact]
    public async Task Version_3_without_area_and_active_window_targets_does_not_support_target_selection()
    {
        var connection = new FakePortalConnection
        {
            Version = 3,
            AvailableTargets = 1 | 2
        };
        var client = new PortalScreenshotClient(connection);
        await client.InitializeAsync();

        Assert.False(client.SupportsTargetSelection);
    }

    [Fact]
    public async Task A_missing_uri_is_an_invalid_response()
    {
        var connection = new FakePortalConnection { ResponseCode = 0 };
        var client = new PortalScreenshotClient(connection);
        await client.InitializeAsync();

        var exception = await Assert.ThrowsAsync<PortalException>(
            () => client.CaptureFullScreenAsync());

        Assert.Equal(PortalErrorCode.InvalidResponse, exception.Code);
    }

    private static string WriteTemporaryPng()
    {
        var path = Path.Combine(
            Path.GetTempPath(),
            "screencap-portal-test-" + Guid.NewGuid().ToString("N") + ".png");
        File.WriteAllBytes(path, TestImages.Create2x2Png());
        return path;
    }

    private sealed class FakePortalConnection : IPortalConnection
    {
        public uint Version { get; set; } = 2;

        public uint AvailableTargets { get; set; }

        public uint ResponseCode { get; set; }

        public Dictionary<string, VariantValue> Results { get; } = new();

        public Task<uint> GetInterfaceVersionAsync(
            string interfaceName,
            CancellationToken cancellationToken = default) => Task.FromResult(Version);

        public Task<uint> GetUInt32PropertyAsync(
            string interfaceName,
            string propertyName,
            CancellationToken cancellationToken = default) => Task.FromResult(AvailableTargets);

        public Task<PortalResponse> CallRequestAsync(
            string interfaceName,
            string member,
            string signature,
            PortalArgumentsWriter writeArguments,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new PortalResponse(ResponseCode, Results));
    }
}
