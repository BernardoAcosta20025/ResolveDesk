using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using ResolveDesk.WebAPI.Realtime;

namespace ResolveDesk.WebAPI.UnitTests;

public sealed class SignalRJwtTokenExtractorTests
{
    [Theory]
    [InlineData("/hubs/tickets")]
    [InlineData("/hubs/tickets/negotiate")]
    [InlineData("/HUBS/TICKETS")]
    public void ExtractAccessToken_OnTicketHubPaths_ReturnsToken(string path)
    {
        var token = SignalRJwtTokenExtractor.ExtractAccessToken(new PathString(path), "eyJhbGciOiJIUzI1NiJ9.payload.sig");

        Assert.Equal("eyJhbGciOiJIUzI1NiJ9.payload.sig", token);
    }

    [Theory]
    [InlineData("/api/tickets")]
    [InlineData("/api/tickets/123")]
    [InlineData("/api/auth/login")]
    [InlineData("/hubs/tickets-other")]
    [InlineData("/health")]
    public void ExtractAccessToken_OnRestOrOtherPaths_ReturnsNull(string path)
    {
        var token = SignalRJwtTokenExtractor.ExtractAccessToken(new PathString(path), "eyJhbGciOiJIUzI1NiJ9.payload.sig");

        Assert.Null(token);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ExtractAccessToken_WhenTokenIsMissingOrWhitespace_ReturnsNull(string? rawToken)
    {
        var token = SignalRJwtTokenExtractor.ExtractAccessToken(new PathString("/hubs/tickets"), rawToken);

        Assert.Null(token);
    }

    [Theory]
    [InlineData("/hubs/tickets")]
    [InlineData("/hubs/tickets/negotiate")]
    public async Task OnMessageReceived_OnTicketHubPaths_SetsContextTokenFromQueryString(string path)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = path;
        httpContext.Request.QueryString = new QueryString("?access_token=jwt-signalr-token");

        var scheme = new AuthenticationScheme(JwtBearerDefaults.AuthenticationScheme, null, typeof(JwtBearerHandler));
        var messageContext = new MessageReceivedContext(httpContext, scheme, new JwtBearerOptions());

        await SignalRJwtTokenExtractor.OnMessageReceived(messageContext);

        Assert.Equal("jwt-signalr-token", messageContext.Token);
    }

    [Fact]
    public async Task OnMessageReceived_OnRestApiPath_LeavesContextTokenNull()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = "/api/tickets";
        httpContext.Request.QueryString = new QueryString("?access_token=jwt-should-be-ignored");

        var scheme = new AuthenticationScheme(JwtBearerDefaults.AuthenticationScheme, null, typeof(JwtBearerHandler));
        var messageContext = new MessageReceivedContext(httpContext, scheme, new JwtBearerOptions());

        await SignalRJwtTokenExtractor.OnMessageReceived(messageContext);

        Assert.Null(messageContext.Token);
    }
}
