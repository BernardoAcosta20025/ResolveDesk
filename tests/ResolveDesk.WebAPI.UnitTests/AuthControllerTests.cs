using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.JsonWebTokens;
using ResolveDesk.Application.DTOs.Auth;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Domain.Enums;
using ResolveDesk.Domain.Exceptions;
using ResolveDesk.WebAPI.Authorization;
using ResolveDesk.WebAPI.Controllers;

namespace ResolveDesk.WebAPI.UnitTests;

public sealed class AuthControllerTests
{
    [Fact]
    public void AuthController_MeAndChangePassword_HaveExpectedRoutesAndAuthenticatedUserPolicy()
    {
        var controllerType = typeof(AuthController);

        Assert.NotNull(controllerType.GetCustomAttribute<ApiControllerAttribute>());

        var routeAttribute = controllerType.GetCustomAttribute<RouteAttribute>();
        Assert.NotNull(routeAttribute);
        Assert.Equal("api/auth", routeAttribute.Template);

        var meMethod = controllerType.GetMethod(nameof(AuthController.Me));
        Assert.NotNull(meMethod);

        var meHttpGet = meMethod.GetCustomAttribute<HttpGetAttribute>();
        Assert.NotNull(meHttpGet);
        Assert.Equal("me", meHttpGet.Template);

        var meAuthorize = meMethod.GetCustomAttribute<AuthorizeAttribute>();
        Assert.NotNull(meAuthorize);
        Assert.Equal(AuthorizationPolicies.AuthenticatedUser, meAuthorize.Policy);

        var changePasswordMethod = controllerType.GetMethod(nameof(AuthController.ChangePassword));
        Assert.NotNull(changePasswordMethod);

        var changePasswordHttpPost = changePasswordMethod.GetCustomAttribute<HttpPostAttribute>();
        Assert.NotNull(changePasswordHttpPost);
        Assert.Equal("change-password", changePasswordHttpPost.Template);

        var changePasswordAuthorize = changePasswordMethod.GetCustomAttribute<AuthorizeAttribute>();
        Assert.NotNull(changePasswordAuthorize);
        Assert.Equal(AuthorizationPolicies.AuthenticatedUser, changePasswordAuthorize.Policy);
    }

    [Fact]
    public async Task Me_WithValidSubClaim_CallsAuthServiceAndReturnsOkWithUserProfileDto()
    {
        var userId = Guid.NewGuid();
        var expectedProfile = new UserProfileDto(
            userId,
            "Laura Gómez",
            "laura.gomez@resolvedesk.local",
            UserRole.Agente,
            IsActive: true,
            CreatedAtUtc: new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc));

        var fakeAuthService = new FakeAuthService(expectedProfile);
        var controller = CreateControllerWithUser(fakeAuthService, userId);
        using var cts = new CancellationTokenSource();

        var actionResult = await controller.Me(cts.Token);

        var okResult = Assert.IsType<OkObjectResult>(actionResult.Result);
        Assert.Equal(StatusCodes.Status200OK, okResult.StatusCode);
        Assert.Same(expectedProfile, okResult.Value);
        Assert.Equal(userId, fakeAuthService.LastProfileUserId);
        Assert.Equal(cts.Token, fakeAuthService.LastCancellationToken);
    }

    [Fact]
    public async Task Me_WithMissingSubClaim_ThrowsUnauthorizedException()
    {
        var fakeAuthService = new FakeAuthService();
        var controller = CreateControllerWithUser(fakeAuthService, userId: null);

        await Assert.ThrowsAsync<UnauthorizedException>(() => controller.Me(CancellationToken.None));
        Assert.Null(fakeAuthService.LastProfileUserId);
    }

    [Fact]
    public async Task ChangePassword_WithValidSubClaim_CallsAuthServiceAndReturnsNoContent()
    {
        var userId = Guid.NewGuid();
        var fakeAuthService = new FakeAuthService();
        var controller = CreateControllerWithUser(fakeAuthService, userId);
        var request = new ChangePasswordRequest("OldPass123!", "NewPass456!");
        using var cts = new CancellationTokenSource();

        var result = await controller.ChangePassword(request, cts.Token);

        var noContentResult = Assert.IsType<NoContentResult>(result);
        Assert.Equal(StatusCodes.Status204NoContent, noContentResult.StatusCode);
        Assert.Equal(userId, fakeAuthService.LastChangePasswordUserId);
        Assert.Same(request, fakeAuthService.LastChangePasswordRequest);
        Assert.Equal(cts.Token, fakeAuthService.LastCancellationToken);
    }

    [Fact]
    public async Task ChangePassword_WithMissingSubClaim_ThrowsUnauthorizedException()
    {
        var fakeAuthService = new FakeAuthService();
        var controller = CreateControllerWithUser(fakeAuthService, userId: null);
        var request = new ChangePasswordRequest("OldPass123!", "NewPass456!");

        await Assert.ThrowsAsync<UnauthorizedException>(
            () => controller.ChangePassword(request, CancellationToken.None));

        Assert.Null(fakeAuthService.LastChangePasswordUserId);
    }

    private static AuthController CreateControllerWithUser(IAuthService authService, Guid? userId)
    {
        var claims = new List<Claim>();
        if (userId.HasValue)
        {
            claims.Add(new Claim(JwtRegisteredClaimNames.Sub, userId.Value.ToString()));
        }

        var identity = new ClaimsIdentity(claims, authenticationType: "Test");
        return new AuthController(authService)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(identity)
                }
            }
        };
    }

    private sealed class FakeAuthService : IAuthService
    {
        private readonly UserProfileDto? _profileResponse;

        public FakeAuthService(UserProfileDto? profileResponse = null)
        {
            _profileResponse = profileResponse;
        }

        public Guid? LastProfileUserId { get; private set; }
        public Guid? LastChangePasswordUserId { get; private set; }
        public ChangePasswordRequest? LastChangePasswordRequest { get; private set; }
        public CancellationToken LastCancellationToken { get; private set; }

        public Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<AuthResponse> RefreshAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task RevokeAsync(RevokeTokenRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<UserProfileDto> GetCurrentUserProfileAsync(Guid userId, CancellationToken cancellationToken = default)
        {
            LastProfileUserId = userId;
            LastCancellationToken = cancellationToken;
            return Task.FromResult(_profileResponse
                ?? throw new InvalidOperationException("No profile response configured."));
        }

        public Task ChangePasswordAsync(
            Guid userId,
            ChangePasswordRequest request,
            CancellationToken cancellationToken = default)
        {
            LastChangePasswordUserId = userId;
            LastChangePasswordRequest = request;
            LastCancellationToken = cancellationToken;
            return Task.CompletedTask;
        }
    }
}
