using ScreenCap.Portal;

namespace ScreenCap.Tests;

public sealed class PortalRequestTests
{
    [Fact]
    public void Builds_the_request_path_from_the_bus_name_and_token()
    {
        var path = PortalRequest.BuildRequestPath(":1.42", "screencap_abc123");

        Assert.Equal(
            "/org/freedesktop/portal/desktop/request/1_42/screencap_abc123",
            path);
    }

    [Fact]
    public void A_token_must_be_a_valid_object_path_element()
    {
        Assert.True(PortalRequest.IsValidToken("screencap_abc123"));
        Assert.False(PortalRequest.IsValidToken(""));
        Assert.False(PortalRequest.IsValidToken("has-dash"));
        Assert.False(PortalRequest.IsValidToken("has.dot"));
        Assert.False(PortalRequest.IsValidToken("has/slash"));
    }

    [Fact]
    public void Rejects_an_invalid_token_when_building_a_path()
    {
        Assert.Throws<ArgumentException>(
            () => PortalRequest.BuildRequestPath(":1.42", "not-a-token"));
    }

    [Fact]
    public void Tokens_are_fresh_and_valid()
    {
        var first = PortalRequest.CreateToken();
        var second = PortalRequest.CreateToken();

        Assert.NotEqual(first, second);
        Assert.True(PortalRequest.IsValidToken(first));
        Assert.True(PortalRequest.IsValidToken(second));
    }
}
