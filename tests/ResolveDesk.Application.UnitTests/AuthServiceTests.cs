using System.Security.Cryptography;
using System.Text;
using ResolveDesk.Application.DTOs.Auth;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Application.Services;
using ResolveDesk.Domain.Entities;
using ResolveDesk.Domain.Enums;
using ResolveDesk.Domain.Exceptions;

namespace ResolveDesk.Application.UnitTests;

public sealed class AuthServiceTests
{
    private readonly InMemoryUserRepository _userRepository = new();
    private readonly InMemoryRefreshTokenRepository _refreshTokenRepository = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakePasswordHasher _passwordHasher = new();
    private readonly FakeTimeProvider _timeProvider = new(new DateTimeOffset(2026, 12, 18, 21, 0, 0, TimeSpan.Zero));
    private readonly FakeJwtTokenGenerator _jwtTokenGenerator;
    private readonly AuthService _sut;

    public AuthServiceTests()
    {
        _jwtTokenGenerator = new FakeJwtTokenGenerator(_timeProvider);
        _sut = new AuthService(
            _userRepository,
            _refreshTokenRepository,
            _unitOfWork,
            _passwordHasher,
            _jwtTokenGenerator,
            _timeProvider);
    }

    [Fact]
    public async Task RegisterAsync_WithValidRequest_CreatesSolicitanteUserNormalizesEmailAndReturnsTokens()
    {
        var request = new RegisterRequest("  Ana Pérez  ", "  Ana.Perez@Example.COM ", "Password123!");

        var response = await _sut.RegisterAsync(request);

        var expectedUtcNow = _timeProvider.GetUtcNow().UtcDateTime;
        Assert.NotNull(response);
        Assert.False(string.IsNullOrWhiteSpace(response.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(response.RefreshToken));
        Assert.Equal(expectedUtcNow.AddMinutes(15), response.AccessTokenExpiresAtUtc);
        Assert.Equal(expectedUtcNow.AddDays(7), response.RefreshTokenExpiresAtUtc);
        Assert.Equal("Ana Pérez", response.User.FullName);
        Assert.Equal("ana.perez@example.com", response.User.Email);
        Assert.Equal(UserRole.Solicitante.ToString(), response.User.Role);

        var persistedUser = Assert.Single(_userRepository.Users);
        Assert.Equal(response.User.Id, persistedUser.Id);
        Assert.Equal("ana.perez@example.com", persistedUser.Email);
        Assert.Equal("ana.perez@example.com", persistedUser.NormalizedEmail);
        Assert.Equal(UserRole.Solicitante, persistedUser.Role);
        Assert.True(persistedUser.IsActive);
        Assert.Equal(expectedUtcNow, persistedUser.CreatedAtUtc);
        Assert.NotEqual(request.Password, persistedUser.PasswordHash);
        Assert.True(_passwordHasher.Verify(request.Password, persistedUser.PasswordHash));

        var persistedToken = Assert.Single(_refreshTokenRepository.Tokens);
        Assert.Equal(persistedUser.Id, persistedToken.UserId);
        Assert.Equal(_jwtTokenGenerator.ComputeSha256Hash(response.RefreshToken), persistedToken.TokenHash);
        Assert.NotEqual(response.RefreshToken, persistedToken.TokenHash);
        Assert.Equal(expectedUtcNow, persistedToken.CreatedAtUtc);
        Assert.Equal(response.RefreshTokenExpiresAtUtc, persistedToken.ExpiresAtUtc);
        Assert.Null(persistedToken.RevokedAtUtc);
        Assert.Equal(1, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task RegisterAsync_WhenNormalizedEmailAlreadyExists_ThrowsConflictException()
    {
        await _sut.RegisterAsync(new RegisterRequest("Usuario Uno", "user@resolvedesk.local", "Password123!"));
        var saveCountBefore = _unitOfWork.SaveChangesCallCount;

        var duplicateRequest = new RegisterRequest("Usuario Dos", "  USER@ResolveDesk.Local ", "OtraClave123!");

        await Assert.ThrowsAsync<ConflictException>(() => _sut.RegisterAsync(duplicateRequest));
        Assert.Single(_userRepository.Users);
        Assert.Single(_refreshTokenRepository.Tokens);
        Assert.Equal(saveCountBefore, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task LoginAsync_WithValidCredentials_ReturnsAuthResponseAndPersistsRefreshToken()
    {
        var user = SeedUser("agente@resolvedesk.local", "SecretPass123!", UserRole.Agente, isActive: true);

        var response = await _sut.LoginAsync(new LoginRequest("  AGENTE@ResolveDesk.Local ", "SecretPass123!"));

        Assert.Equal(user.Id, response.User.Id);
        Assert.Equal(user.Email, response.User.Email);
        Assert.Equal(UserRole.Agente.ToString(), response.User.Role);
        Assert.Single(_refreshTokenRepository.Tokens);
        Assert.Equal(1, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task LoginAsync_WithWrongPasswordOrUnknownEmail_ThrowsUnauthorizedExceptionWithSameGenericMessage()
    {
        SeedUser("active@resolvedesk.local", "CorrectPass123!", UserRole.Solicitante, isActive: true);

        var wrongEmailException = await Assert.ThrowsAsync<UnauthorizedException>(
            () => _sut.LoginAsync(new LoginRequest("missing@resolvedesk.local", "CorrectPass123!")));

        var wrongPasswordException = await Assert.ThrowsAsync<UnauthorizedException>(
            () => _sut.LoginAsync(new LoginRequest("active@resolvedesk.local", "WrongPass999!")));

        Assert.Equal(wrongEmailException.Message, wrongPasswordException.Message);
        Assert.Empty(_refreshTokenRepository.Tokens);
        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task LoginAsync_WhenUserIsInactive_ThrowsUnauthorizedExceptionWithGenericMessage()
    {
        SeedUser("inactive@resolvedesk.local", "CorrectPass123!", UserRole.Solicitante, isActive: false);

        var ex = await Assert.ThrowsAsync<UnauthorizedException>(
            () => _sut.LoginAsync(new LoginRequest("inactive@resolvedesk.local", "CorrectPass123!")));

        Assert.Equal("Credenciales inválidas.", ex.Message);
        Assert.Empty(_refreshTokenRepository.Tokens);
        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task RefreshAsync_WithValidToken_RotatesTokenAndRecordsReplacedByTokenHash()
    {
        var initialAuth = await _sut.RegisterAsync(
            new RegisterRequest("Carlos López", "carlos@resolvedesk.local", "Password123!"));
        var originalHash = _jwtTokenGenerator.ComputeSha256Hash(initialAuth.RefreshToken);

        _timeProvider.Advance(TimeSpan.FromHours(1));
        var rotationUtcNow = _timeProvider.GetUtcNow().UtcDateTime;

        var refreshedAuth = await _sut.RefreshAsync(new RefreshTokenRequest(initialAuth.RefreshToken));
        var newHash = _jwtTokenGenerator.ComputeSha256Hash(refreshedAuth.RefreshToken);

        Assert.NotEqual(initialAuth.AccessToken, refreshedAuth.AccessToken);
        Assert.NotEqual(initialAuth.RefreshToken, refreshedAuth.RefreshToken);
        Assert.Equal(rotationUtcNow.AddMinutes(15), refreshedAuth.AccessTokenExpiresAtUtc);
        Assert.Equal(rotationUtcNow.AddDays(7), refreshedAuth.RefreshTokenExpiresAtUtc);

        Assert.Equal(2, _refreshTokenRepository.Tokens.Count);
        var oldToken = _refreshTokenRepository.Tokens.Single(t => t.TokenHash == originalHash);
        var newToken = _refreshTokenRepository.Tokens.Single(t => t.TokenHash == newHash);

        Assert.Equal(rotationUtcNow, oldToken.RevokedAtUtc);
        Assert.Equal(newHash, oldToken.ReplacedByTokenHash);
        Assert.Null(newToken.RevokedAtUtc);
        Assert.Null(newToken.ReplacedByTokenHash);
        Assert.Equal(rotationUtcNow, newToken.CreatedAtUtc);
        Assert.Equal(2, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task RefreshAsync_WhenRevokedTokenIsReused_RevokesAllActiveTokensForUserAndThrowsUnauthorizedException()
    {
        var firstSession = await _sut.RegisterAsync(
            new RegisterRequest("María Gómez", "maria@resolvedesk.local", "Password123!"));

        _timeProvider.Advance(TimeSpan.FromMinutes(10));
        var secondSession = await _sut.LoginAsync(
            new LoginRequest("maria@resolvedesk.local", "Password123!"));

        // Rotate first session so firstSession.RefreshToken becomes revoked.
        _timeProvider.Advance(TimeSpan.FromMinutes(10));
        var rotatedFirstSession = await _sut.RefreshAsync(
            new RefreshTokenRequest(firstSession.RefreshToken));

        // Seed another user's active token to verify reuse revocation is scoped only to the compromised user.
        var otherUserAuth = await _sut.RegisterAsync(
            new RegisterRequest("Otro Usuario", "otro@resolvedesk.local", "Password123!"));

        _timeProvider.Advance(TimeSpan.FromMinutes(5));
        var detectionUtcNow = _timeProvider.GetUtcNow().UtcDateTime;
        var savesBeforeReuse = _unitOfWork.SaveChangesCallCount;

        // Replay the already-revoked refresh token.
        await Assert.ThrowsAsync<UnauthorizedException>(
            () => _sut.RefreshAsync(new RefreshTokenRequest(firstSession.RefreshToken)));

        var compromisedUserTokens = _refreshTokenRepository.Tokens
            .Where(t => t.UserId == firstSession.User.Id)
            .ToList();

        Assert.Equal(3, compromisedUserTokens.Count);
        Assert.All(compromisedUserTokens, token => Assert.NotNull(token.RevokedAtUtc));

        var secondSessionToken = compromisedUserTokens.Single(
            t => t.TokenHash == _jwtTokenGenerator.ComputeSha256Hash(secondSession.RefreshToken));
        var rotatedFirstToken = compromisedUserTokens.Single(
            t => t.TokenHash == _jwtTokenGenerator.ComputeSha256Hash(rotatedFirstSession.RefreshToken));

        Assert.Equal(detectionUtcNow, secondSessionToken.RevokedAtUtc);
        Assert.Equal(detectionUtcNow, rotatedFirstToken.RevokedAtUtc);
        Assert.Equal(savesBeforeReuse + 1, _unitOfWork.SaveChangesCallCount);

        var otherUserToken = _refreshTokenRepository.Tokens.Single(
            t => t.UserId == otherUserAuth.User.Id);
        Assert.Null(otherUserToken.RevokedAtUtc);
    }

    [Fact]
    public async Task RefreshAsync_WhenTokenIsExpired_ThrowsUnauthorizedException()
    {
        var auth = await _sut.RegisterAsync(
            new RegisterRequest("Luis Díaz", "luis@resolvedesk.local", "Password123!"));

        _timeProvider.Advance(TimeSpan.FromDays(8));

        await Assert.ThrowsAsync<UnauthorizedException>(
            () => _sut.RefreshAsync(new RefreshTokenRequest(auth.RefreshToken)));
    }

    [Fact]
    public async Task RevokeAsync_WhenTokenIsActive_RevokesTokenAndPersists()
    {
        var auth = await _sut.RegisterAsync(
            new RegisterRequest("Sofía Ruiz", "sofia@resolvedesk.local", "Password123!"));

        _timeProvider.Advance(TimeSpan.FromMinutes(30));
        var revokeUtcNow = _timeProvider.GetUtcNow().UtcDateTime;

        await _sut.RevokeAsync(new RevokeTokenRequest(auth.RefreshToken));

        var token = Assert.Single(_refreshTokenRepository.Tokens);
        Assert.Equal(revokeUtcNow, token.RevokedAtUtc);
        Assert.Equal(2, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task RevokeAsync_WhenTokenIsUnknownOrAlreadyRevoked_IsNoOp()
    {
        await _sut.RevokeAsync(new RevokeTokenRequest("non-existent-token"));
        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task GetCurrentUserProfileAsync_WhenUserExistsAndIsActive_ReturnsFullProfileDto()
    {
        var user = SeedUser("laura.gomez@resolvedesk.local", "Password123!", UserRole.Agente, isActive: true);
        user.FullName = "Laura Gómez";

        var profile = await _sut.GetCurrentUserProfileAsync(user.Id);

        Assert.Equal(user.Id, profile.Id);
        Assert.Equal("Laura Gómez", profile.FullName);
        Assert.Equal("laura.gomez@resolvedesk.local", profile.Email);
        Assert.Equal(UserRole.Agente, profile.Role);
        Assert.True(profile.IsActive);
        Assert.Equal(user.CreatedAtUtc, profile.CreatedAtUtc);
    }

    [Fact]
    public async Task GetCurrentUserProfileAsync_WhenUserDoesNotExist_ThrowsUnauthorizedException()
    {
        await Assert.ThrowsAsync<UnauthorizedException>(
            () => _sut.GetCurrentUserProfileAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetCurrentUserProfileAsync_WhenUserIsInactive_ThrowsUnauthorizedException()
    {
        var user = SeedUser("inactive.profile@resolvedesk.local", "Password123!", UserRole.Solicitante, isActive: false);

        await Assert.ThrowsAsync<UnauthorizedException>(
            () => _sut.GetCurrentUserProfileAsync(user.Id));
    }

    [Fact]
    public async Task ChangePasswordAsync_WithValidRequest_UpdatesPasswordHashAndPersists()
    {
        var user = SeedUser("usuario@resolvedesk.local", "CurrentPass123!", UserRole.Solicitante, isActive: true);
        var originalHash = user.PasswordHash;

        await _sut.ChangePasswordAsync(
            user.Id,
            new ChangePasswordRequest("CurrentPass123!", "NewSecurePass456!"));

        Assert.NotEqual(originalHash, user.PasswordHash);
        Assert.True(_passwordHasher.Verify("NewSecurePass456!", user.PasswordHash));
        Assert.False(_passwordHasher.Verify("CurrentPass123!", user.PasswordHash));
        Assert.Equal(1, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task ChangePasswordAsync_WhenCurrentPasswordIsIncorrect_ThrowsBusinessRuleExceptionAndDoesNotSave()
    {
        var user = SeedUser("usuario@resolvedesk.local", "CurrentPass123!", UserRole.Solicitante, isActive: true);
        var originalHash = user.PasswordHash;

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(
            () => _sut.ChangePasswordAsync(
                user.Id,
                new ChangePasswordRequest("WrongPass999!", "NewSecurePass456!")));

        Assert.Equal("La contraseña actual es incorrecta.", ex.Message);
        Assert.Equal(originalHash, user.PasswordHash);
        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task ChangePasswordAsync_WhenNewPasswordEqualsCurrentPassword_ThrowsBusinessRuleExceptionAndDoesNotSave()
    {
        var user = SeedUser("usuario@resolvedesk.local", "SamePassword123!", UserRole.Agente, isActive: true);
        var originalHash = user.PasswordHash;

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(
            () => _sut.ChangePasswordAsync(
                user.Id,
                new ChangePasswordRequest("SamePassword123!", "SamePassword123!")));

        Assert.Equal("La nueva contraseña debe ser diferente a la actual.", ex.Message);
        Assert.Equal(originalHash, user.PasswordHash);
        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task ChangePasswordAsync_WhenUserDoesNotExist_ThrowsUnauthorizedException()
    {
        await Assert.ThrowsAsync<UnauthorizedException>(
            () => _sut.ChangePasswordAsync(
                Guid.NewGuid(),
                new ChangePasswordRequest("CurrentPass123!", "NewSecurePass456!")));

        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task ChangePasswordAsync_WhenUserIsInactive_ThrowsUnauthorizedException()
    {
        var user = SeedUser("inactive@resolvedesk.local", "CurrentPass123!", UserRole.Solicitante, isActive: false);
        var originalHash = user.PasswordHash;

        await Assert.ThrowsAsync<UnauthorizedException>(
            () => _sut.ChangePasswordAsync(
                user.Id,
                new ChangePasswordRequest("CurrentPass123!", "NewSecurePass456!")));

        Assert.Equal(originalHash, user.PasswordHash);
        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    private User SeedUser(string email, string password, UserRole role, bool isActive)
    {
        var normalized = email.Trim().ToLowerInvariant();
        var user = new User
        {
            Id = Guid.NewGuid(),
            FullName = "Seed User",
            Email = normalized,
            NormalizedEmail = normalized,
            PasswordHash = _passwordHasher.Hash(password),
            Role = role,
            IsActive = isActive,
            CreatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime
        };

        _userRepository.Users.Add(user);
        return user;
    }

    private sealed class FakeTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow;

        public FakeTimeProvider(DateTimeOffset initialUtcNow)
        {
            _utcNow = initialUtcNow;
        }

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
    }

    private sealed class InMemoryUserRepository : IUserRepository
    {
        public List<User> Users { get; } = new();

        public Task<IReadOnlyList<User>> GetAllAsync(
            UserRole? role = null,
            bool? isActive = null,
            CancellationToken cancellationToken = default)
        {
            IEnumerable<User> query = Users;

            if (role.HasValue)
            {
                query = query.Where(u => u.Role == role.Value);
            }

            if (isActive.HasValue)
            {
                query = query.Where(u => u.IsActive == isActive.Value);
            }

            IReadOnlyList<User> result = query.OrderBy(u => u.FullName).ToList();
            return Task.FromResult(result);
        }

        public Task<IReadOnlyList<User>> GetActiveByRolesAsync(
            IReadOnlyCollection<UserRole> roles,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<User> result = Users
                .Where(u => u.IsActive && roles.Contains(u.Role))
                .OrderBy(u => u.FullName)
                .ThenBy(u => u.Email)
                .ToList();
            return Task.FromResult(result);
        }

        public Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Users.FirstOrDefault(u => u.Id == id));

        public Task<User?> GetByNormalizedEmailAsync(string normalizedEmail, CancellationToken cancellationToken = default) =>
            Task.FromResult(Users.FirstOrDefault(u => u.NormalizedEmail == normalizedEmail));

        public Task<bool> ExistsByNormalizedEmailAsync(string normalizedEmail, CancellationToken cancellationToken = default) =>
            Task.FromResult(Users.Any(u => u.NormalizedEmail == normalizedEmail));

        public Task<int> CountActiveByRoleAsync(UserRole role, CancellationToken cancellationToken = default) =>
            Task.FromResult(Users.Count(u => u.Role == role && u.IsActive));

        public Task AddAsync(User user, CancellationToken cancellationToken = default)
        {
            Users.Add(user);
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryRefreshTokenRepository : IRefreshTokenRepository
    {
        public List<RefreshToken> Tokens { get; } = new();

        public Task<RefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default) =>
            Task.FromResult(Tokens.FirstOrDefault(t => t.TokenHash == tokenHash));

        public Task<IReadOnlyList<RefreshToken>> GetActiveByUserIdAsync(
            Guid userId,
            DateTime utcNow,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<RefreshToken> active = Tokens
                .Where(t => t.UserId == userId && t.RevokedAtUtc == null && t.ExpiresAtUtc > utcNow)
                .ToList();

            return Task.FromResult(active);
        }

        public Task AddAsync(RefreshToken refreshToken, CancellationToken cancellationToken = default)
        {
            Tokens.Add(refreshToken);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int SaveChangesCallCount { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveChangesCallCount++;
            return Task.FromResult(1);
        }

        public Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> action,
            CancellationToken cancellationToken = default) =>
            action(cancellationToken);

        public Task<TResult> ExecuteInTransactionAsync<TResult>(
            Func<CancellationToken, Task<TResult>> action,
            CancellationToken cancellationToken = default) =>
            action(cancellationToken);
    }

    private sealed class FakePasswordHasher : IPasswordHasher
    {
        public string Hash(string password) => $"HASH::{password}";

        public bool Verify(string password, string passwordHash) => passwordHash == $"HASH::{password}";
    }

    private sealed class FakeJwtTokenGenerator : IJwtTokenGenerator
    {
        private readonly TimeProvider _timeProvider;
        private int _sequence;

        public FakeJwtTokenGenerator(TimeProvider timeProvider)
        {
            _timeProvider = timeProvider;
        }

        public (string Token, DateTime ExpiresAtUtc) GenerateAccessToken(User user)
        {
            var seq = Interlocked.Increment(ref _sequence);
            var expiresAtUtc = _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(15);
            return ($"access-token-{user.Id:N}-{seq}", expiresAtUtc);
        }

        public (string Token, DateTime ExpiresAtUtc) GenerateRefreshToken()
        {
            var seq = Interlocked.Increment(ref _sequence);
            var expiresAtUtc = _timeProvider.GetUtcNow().UtcDateTime.AddDays(7);
            return ($"refresh-token-{seq}-{Guid.NewGuid():N}", expiresAtUtc);
        }

        public string ComputeSha256Hash(string token)
        {
            var bytes = Encoding.UTF8.GetBytes(token);
            return Convert.ToHexStringLower(SHA256.HashData(bytes));
        }
    }
}
