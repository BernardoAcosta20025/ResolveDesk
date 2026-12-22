using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using ResolveDesk.Domain.Enums;
using ResolveDesk.Domain.Exceptions;

namespace ResolveDesk.WebAPI.Authorization;

public static class ClaimsPrincipalExtensions
{
    public static (Guid UserId, UserRole Role) GetCurrentActor(this ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);

        var sub = user.FindFirstValue(JwtRegisteredClaimNames.Sub)
            ?? user.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!Guid.TryParse(sub, out var userId))
        {
            throw new UnauthorizedException("El token no contiene un identificador de usuario válido.");
        }

        var roleValue = user.FindFirstValue("role")
            ?? user.FindFirstValue(ClaimTypes.Role);

        if (!Enum.TryParse<UserRole>(roleValue, ignoreCase: true, out var role) || !Enum.IsDefined(role))
        {
            throw new UnauthorizedException("El token no contiene un rol de usuario válido.");
        }

        return (userId, role);
    }
}
