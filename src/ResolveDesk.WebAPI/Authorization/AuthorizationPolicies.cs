namespace ResolveDesk.WebAPI.Authorization;

public static class AuthorizationPolicies
{
    public const string AdminOnly = nameof(AdminOnly);
    public const string AgentOrAdmin = nameof(AgentOrAdmin);
    public const string AuthenticatedUser = nameof(AuthenticatedUser);
}
