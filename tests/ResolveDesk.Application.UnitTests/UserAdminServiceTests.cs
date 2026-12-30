using ResolveDesk.Application.DTOs.Users;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Application.Services;
using ResolveDesk.Domain.Entities;
using ResolveDesk.Domain.Enums;
using ResolveDesk.Domain.Exceptions;

namespace ResolveDesk.Application.UnitTests;

public sealed class UserAdminServiceTests
{
    private readonly InMemoryUserRepository _userRepository = new();
    private readonly InMemoryRefreshTokenRepository _refreshTokenRepository = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakePasswordHasher _passwordHasher = new();
    private readonly FakeTimeProvider _timeProvider = new(new DateTimeOffset(2026, 12, 19, 20, 0, 0, TimeSpan.Zero));
    private readonly UserAdminService _sut;

    public UserAdminServiceTests()
    {
        _sut = new UserAdminService(
            _userRepository,
            _refreshTokenRepository,
            _unitOfWork,
            _passwordHasher,
            _timeProvider);
    }

    [Fact]
    public async Task GetAllAsync_AppliesOptionalRoleAndIsActiveFilters()
    {
        SeedUser("Admin Activo", "admin@resolvedesk.local", UserRole.Administrador, isActive: true);
        SeedUser("Agente Activo", "agente1@resolvedesk.local", UserRole.Agente, isActive: true);
        SeedUser("Agente Inactivo", "agente2@resolvedesk.local", UserRole.Agente, isActive: false);
        SeedUser("Solicitante Activo", "user@resolvedesk.local", UserRole.Solicitante, isActive: true);

        var all = await _sut.GetAllAsync();
        var activeAgents = await _sut.GetAllAsync(role: UserRole.Agente, isActive: true);
        var inactiveUsers = await _sut.GetAllAsync(isActive: false);

        Assert.Equal(4, all.Count);
        var singleActiveAgent = Assert.Single(activeAgents);
        Assert.Equal("agente1@resolvedesk.local", singleActiveAgent.Email);
        var singleInactive = Assert.Single(inactiveUsers);
        Assert.Equal("agente2@resolvedesk.local", singleInactive.Email);
    }

    [Fact]
    public async Task GetByIdAsync_WhenUserDoesNotExist_ThrowsNotFoundException()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.GetByIdAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task CreateAsync_WithValidRequest_NormalizesEmailHashesPasswordAndPersists()
    {
        var request = new CreateUserRequest("  Laura Méndez  ", "  Laura.Mendez@ResolveDesk.Local ", "SecurePass123!", UserRole.Agente);

        var result = await _sut.CreateAsync(request);

        var expectedUtcNow = _timeProvider.GetUtcNow().UtcDateTime;
        Assert.Equal("Laura Méndez", result.FullName);
        Assert.Equal("laura.mendez@resolvedesk.local", result.Email);
        Assert.Equal(UserRole.Agente.ToString(), result.Role);
        Assert.True(result.IsActive);
        Assert.Equal(expectedUtcNow, result.CreatedAtUtc);

        var persisted = Assert.Single(_userRepository.Users);
        Assert.Equal("laura.mendez@resolvedesk.local", persisted.NormalizedEmail);
        Assert.True(_passwordHasher.Verify("SecurePass123!", persisted.PasswordHash));
        Assert.Equal(1, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task CreateAsync_WhenEmailAlreadyExists_ThrowsConflictException()
    {
        SeedUser("Existente", "dup@resolvedesk.local", UserRole.Solicitante, isActive: true);

        await Assert.ThrowsAsync<ConflictException>(
            () => _sut.CreateAsync(new CreateUserRequest("Otro", "  DUP@ResolveDesk.Local ", "Password123!", UserRole.Agente)));

        Assert.Single(_userRepository.Users);
        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task UpdateRoleAsync_WhenAdminTriesToChangeOwnRole_ThrowsForbiddenException()
    {
        var admin = SeedUser("Admin Principal", "admin@resolvedesk.local", UserRole.Administrador, isActive: true);
        SeedUser("Admin Secundario", "admin2@resolvedesk.local", UserRole.Administrador, isActive: true);

        await Assert.ThrowsAsync<ForbiddenException>(
            () => _sut.UpdateRoleAsync(admin.Id, new UpdateUserRoleRequest(UserRole.Agente), actorUserId: admin.Id));

        Assert.Equal(UserRole.Administrador, admin.Role);
        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task UpdateRoleAsync_WhenDemotingLastActiveAdmin_ThrowsBusinessRuleException()
    {
        var lastAdmin = SeedUser("Único Admin", "only.admin@resolvedesk.local", UserRole.Administrador, isActive: true);
        var otherActorId = Guid.NewGuid();

        await Assert.ThrowsAsync<BusinessRuleException>(
            () => _sut.UpdateRoleAsync(lastAdmin.Id, new UpdateUserRoleRequest(UserRole.Agente), actorUserId: otherActorId));

        Assert.Equal(UserRole.Administrador, lastAdmin.Role);
        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task UpdateRoleAsync_WhenValid_ChangesRoleAndRevokesAllActiveRefreshTokensOfTargetUser()
    {
        var actorAdmin = SeedUser("Admin Uno", "admin1@resolvedesk.local", UserRole.Administrador, isActive: true);
        var targetAdmin = SeedUser("Admin Dos", "admin2@resolvedesk.local", UserRole.Administrador, isActive: true);

        var targetToken1 = SeedRefreshToken(targetAdmin.Id, expiresAtUtc: _timeProvider.GetUtcNow().UtcDateTime.AddDays(3));
        var targetToken2 = SeedRefreshToken(targetAdmin.Id, expiresAtUtc: _timeProvider.GetUtcNow().UtcDateTime.AddDays(5));
        var expiredToken = SeedRefreshToken(targetAdmin.Id, expiresAtUtc: _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(-10));
        var actorToken = SeedRefreshToken(actorAdmin.Id, expiresAtUtc: _timeProvider.GetUtcNow().UtcDateTime.AddDays(5));

        var updated = await _sut.UpdateRoleAsync(
            targetAdmin.Id,
            new UpdateUserRoleRequest(UserRole.Agente),
            actorUserId: actorAdmin.Id);

        var expectedRevokedAt = _timeProvider.GetUtcNow().UtcDateTime;
        Assert.Equal(UserRole.Agente.ToString(), updated.Role);
        Assert.Equal(UserRole.Agente, targetAdmin.Role);
        Assert.Equal(expectedRevokedAt, targetToken1.RevokedAtUtc);
        Assert.Equal(expectedRevokedAt, targetToken2.RevokedAtUtc);
        Assert.Null(expiredToken.RevokedAtUtc);
        Assert.Null(actorToken.RevokedAtUtc);
        Assert.Equal(1, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task UpdateStatusAsync_WhenAdminTriesToDeactivateSelf_ThrowsForbiddenException()
    {
        var admin = SeedUser("Admin", "admin@resolvedesk.local", UserRole.Administrador, isActive: true);
        SeedUser("Admin 2", "admin2@resolvedesk.local", UserRole.Administrador, isActive: true);

        await Assert.ThrowsAsync<ForbiddenException>(
            () => _sut.UpdateStatusAsync(admin.Id, new UpdateUserStatusRequest(false), actorUserId: admin.Id));

        Assert.True(admin.IsActive);
        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task UpdateStatusAsync_WhenDeactivatingLastActiveAdmin_ThrowsBusinessRuleException()
    {
        var lastAdmin = SeedUser("Único Admin", "only.admin@resolvedesk.local", UserRole.Administrador, isActive: true);
        var otherActorId = Guid.NewGuid();

        await Assert.ThrowsAsync<BusinessRuleException>(
            () => _sut.UpdateStatusAsync(lastAdmin.Id, new UpdateUserStatusRequest(false), actorUserId: otherActorId));

        Assert.True(lastAdmin.IsActive);
        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task UpdateStatusAsync_WhenDeactivatingUser_UpdatesStatusAndRevokesActiveRefreshTokens()
    {
        var actorAdmin = SeedUser("Admin", "admin@resolvedesk.local", UserRole.Administrador, isActive: true);
        var agent = SeedUser("Agente", "agente@resolvedesk.local", UserRole.Agente, isActive: true);

        var activeToken1 = SeedRefreshToken(agent.Id, expiresAtUtc: _timeProvider.GetUtcNow().UtcDateTime.AddDays(2));
        var activeToken2 = SeedRefreshToken(agent.Id, expiresAtUtc: _timeProvider.GetUtcNow().UtcDateTime.AddDays(4));
        var adminToken = SeedRefreshToken(actorAdmin.Id, expiresAtUtc: _timeProvider.GetUtcNow().UtcDateTime.AddDays(4));

        var updated = await _sut.UpdateStatusAsync(
            agent.Id,
            new UpdateUserStatusRequest(false),
            actorUserId: actorAdmin.Id);

        var expectedRevokedAt = _timeProvider.GetUtcNow().UtcDateTime;
        Assert.False(updated.IsActive);
        Assert.False(agent.IsActive);
        Assert.Equal(expectedRevokedAt, activeToken1.RevokedAtUtc);
        Assert.Equal(expectedRevokedAt, activeToken2.RevokedAtUtc);
        Assert.Null(adminToken.RevokedAtUtc);
        Assert.Equal(1, _unitOfWork.SaveChangesCallCount);
    }

    private User SeedUser(string fullName, string email, UserRole role, bool isActive)
    {
        var normalized = email.Trim().ToLowerInvariant();
        var user = new User
        {
            Id = Guid.NewGuid(),
            FullName = fullName,
            Email = normalized,
            NormalizedEmail = normalized,
            PasswordHash = _passwordHasher.Hash("Password123!"),
            Role = role,
            IsActive = isActive,
            CreatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime
        };

        _userRepository.Users.Add(user);
        return user;
    }

    private RefreshToken SeedRefreshToken(Guid userId, DateTime expiresAtUtc, DateTime? revokedAtUtc = null)
    {
        var token = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TokenHash = $"hash-{Guid.NewGuid():N}",
            CreatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime.AddHours(-1),
            ExpiresAtUtc = expiresAtUtc,
            RevokedAtUtc = revokedAtUtc
        };

        _refreshTokenRepository.Tokens.Add(token);
        return token;
    }

    private sealed class FakeTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _utcNow;

        public FakeTimeProvider(DateTimeOffset utcNow) => _utcNow = utcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;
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
}
