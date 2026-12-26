using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace ResolveDesk.WebAPI.Realtime;

public static class SignalRJwtTokenExtractor
{
    public const string TicketHubPath = "/hubs/tickets";
    public const string AccessTokenQueryParameter = "access_token";

    public static string? ExtractAccessToken(PathString requestPath, string? queryAccessToken)
    {
        if (string.IsNullOrWhiteSpace(queryAccessToken))
        {
            return null;
        }

        if (!requestPath.StartsWithSegments(TicketHubPath, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return queryAccessToken.Trim();
    }

    public static Task OnMessageReceived(MessageReceivedContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var accessToken = ExtractAccessToken(
            context.HttpContext.Request.Path,
            context.Request.Query[AccessTokenQueryParameter]);

        if (accessToken is not null)
        {
            context.Token = accessToken;
        }

        return Task.CompletedTask;
    }
}
