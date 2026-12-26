using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using ResolveDesk.WebAPI.Realtime;

namespace ResolveDesk.WebAPI.UnitTests;

public sealed class SubClaimUserIdProviderTests
{
    private readonly SubClaimUserIdProvider _sut = new();

    [Fact]
    public void GetUserId_WithSubClaim_ReturnsSubValue()
    {
        var userId = Guid.NewGuid().ToString("D");
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, userId)], "Bearer"));
        var connection = FakeConnectionContext.CreateHubConnectionContext(principal);

        var result = _sut.GetUserId(connection);

        Assert.Equal(userId, result);
    }

    [Fact]
    public void GetUserId_WithSubAndNameIdentifier_PrioritizesSubClaim()
    {
        var subId = Guid.NewGuid().ToString("D");
        var nameIdentifierId = Guid.NewGuid().ToString("D");
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, nameIdentifierId),
            new Claim(JwtRegisteredClaimNames.Sub, subId)
        ], "Bearer"));
        var connection = FakeConnectionContext.CreateHubConnectionContext(principal);

        var result = _sut.GetUserId(connection);

        Assert.Equal(subId, result);
    }

    [Fact]
    public void GetUserId_WithoutSubClaim_FallsBackToNameIdentifier()
    {
        var nameIdentifierId = Guid.NewGuid().ToString("D");
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, nameIdentifierId)], "Bearer"));
        var connection = FakeConnectionContext.CreateHubConnectionContext(principal);

        var result = _sut.GetUserId(connection);

        Assert.Equal(nameIdentifierId, result);
    }

    [Fact]
    public void GetUserId_WithoutIdentityClaims_ReturnsNull()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim("role", "Solicitante")], "Bearer"));
        var connection = FakeConnectionContext.CreateHubConnectionContext(principal);

        var result = _sut.GetUserId(connection);

        Assert.Null(result);
    }
}
