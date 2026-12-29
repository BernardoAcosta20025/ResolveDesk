using ResolveDesk.Application.DTOs.Auth;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Domain.Entities;
using ResolveDesk.Domain.Enums;
using ResolveDesk.Domain.Exceptions;

namespace ResolveDesk.Application.Services;

public sealed class AuthService : IAuthService
{
    private const string InvalidCredentialsMessage = "Credenciales inválidas.";
    private const string InvalidRefreshTokenMessage = "Refresh token inválido o expirado.";
    private const string InvalidSessionMessage = "La sesión de usuario no es válida o la cuenta está inactiva.";
    private const string IncorrectCurrentPasswordMessage = "La contraseña actual es incorrecta.";
    private const string SamePasswordMessage = "La nueva contraseña debe ser diferente a la actual.";
    private const int MinPasswordLength = 8;
    private const int MaxPasswordLength = 128;

    private readonly IUserRepository _userRepository;
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;
    private readonly TimeProvider _timeProvider;

    public AuthService(
        IUserRepository userRepository,
        IRefreshTokenRepository refreshTokenRepository,
        IUnitOfWork unitOfWork,
        IPasswordHasher passwordHasher,
        IJwtTokenGenerator jwtTokenGenerator,
        TimeProvider timeProvider)
    {
        _userRepository = userRepository ?? throw new ArgumentNullException(nameof(userRepository));
        _refreshTokenRepository = refreshTokenRepository ?? throw new ArgumentNullException(nameof(refreshTokenRepository));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _passwordHasher = passwordHasher ?? throw new ArgumentNullException(nameof(passwordHasher));
        _jwtTokenGenerator = jwtTokenGenerator ?? throw new ArgumentNullException(nameof(jwtTokenGenerator));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.FullName);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Email);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Password);

        var normalizedEmail = NormalizeEmail(request.Email);

        if (await _userRepository.ExistsByNormalizedEmailAsync(normalizedEmail, cancellationToken))
        {
            throw new ConflictException("Ya existe un usuario registrado con ese correo electrónico.");
        }

        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;

        var user = new User
        {
            Id = Guid.NewGuid(),
            FullName = request.FullName.Trim(),
            Email = normalizedEmail,
            NormalizedEmail = normalizedEmail,
            PasswordHash = _passwordHasher.Hash(request.Password),
            Role = UserRole.Solicitante,
            IsActive = true,
            CreatedAtUtc = utcNow
        };

        await _userRepository.AddAsync(user, cancellationToken);

        var (authResponse, refreshTokenEntity) = IssueTokens(user, utcNow);
        await _refreshTokenRepository.AddAsync(refreshTokenEntity, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return authResponse;
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
        {
            throw new UnauthorizedException(InvalidCredentialsMessage);
        }

        var normalizedEmail = NormalizeEmail(request.Email);
        var user = await _userRepository.GetByNormalizedEmailAsync(normalizedEmail, cancellationToken);

        if (user is null || !user.IsActive || !_passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            throw new UnauthorizedException(InvalidCredentialsMessage);
        }

        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        var (authResponse, refreshTokenEntity) = IssueTokens(user, utcNow);

        await _refreshTokenRepository.AddAsync(refreshTokenEntity, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return authResponse;
    }

    public async Task<AuthResponse> RefreshAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            throw new UnauthorizedException(InvalidRefreshTokenMessage);
        }

        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        var tokenHash = _jwtTokenGenerator.ComputeSha256Hash(request.RefreshToken);
        var storedToken = await _refreshTokenRepository.GetByTokenHashAsync(tokenHash, cancellationToken);

        if (storedToken is null)
        {
            throw new UnauthorizedException(InvalidRefreshTokenMessage);
        }

        if (storedToken.RevokedAtUtc is not null)
        {
            var activeTokens = await _refreshTokenRepository.GetActiveByUserIdAsync(
                storedToken.UserId,
                utcNow,
                cancellationToken);

            foreach (var activeToken in activeTokens)
            {
                activeToken.RevokedAtUtc = utcNow;
            }

            if (activeTokens.Count > 0)
            {
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }

            throw new UnauthorizedException(InvalidRefreshTokenMessage);
        }

        if (storedToken.ExpiresAtUtc <= utcNow)
        {
            throw new UnauthorizedException(InvalidRefreshTokenMessage);
        }

        var user = storedToken.User ?? await _userRepository.GetByIdAsync(storedToken.UserId, cancellationToken);
        if (user is null || !user.IsActive)
        {
            storedToken.RevokedAtUtc = utcNow;
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            throw new UnauthorizedException(InvalidRefreshTokenMessage);
        }

        var (authResponse, newRefreshTokenEntity) = IssueTokens(user, utcNow);

        storedToken.RevokedAtUtc = utcNow;
        storedToken.ReplacedByTokenHash = newRefreshTokenEntity.TokenHash;

        await _refreshTokenRepository.AddAsync(newRefreshTokenEntity, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return authResponse;
    }

    public async Task RevokeAsync(RevokeTokenRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return;
        }

        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        var tokenHash = _jwtTokenGenerator.ComputeSha256Hash(request.RefreshToken);
        var storedToken = await _refreshTokenRepository.GetByTokenHashAsync(tokenHash, cancellationToken);

        if (storedToken is null || storedToken.RevokedAtUtc is not null || storedToken.ExpiresAtUtc <= utcNow)
        {
            return;
        }

        storedToken.RevokedAtUtc = utcNow;
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<UserProfileDto> GetCurrentUserProfileAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await _userRepository.GetByIdAsync(userId, cancellationToken);
        if (user is null || !user.IsActive)
        {
            throw new UnauthorizedException(InvalidSessionMessage);
        }

        return new UserProfileDto(
            user.Id,
            user.FullName,
            user.Email,
            user.Role,
            user.IsActive,
            user.CreatedAtUtc);
    }

    public async Task ChangePasswordAsync(
        Guid userId,
        ChangePasswordRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var user = await _userRepository.GetByIdAsync(userId, cancellationToken);
        if (user is null || !user.IsActive)
        {
            throw new UnauthorizedException(InvalidSessionMessage);
        }

        if (string.IsNullOrEmpty(request.CurrentPassword) ||
            !_passwordHasher.Verify(request.CurrentPassword, user.PasswordHash))
        {
            throw new BusinessRuleException(IncorrectCurrentPasswordMessage);
        }

        if (string.IsNullOrWhiteSpace(request.NewPassword) ||
            request.NewPassword.Length < MinPasswordLength ||
            request.NewPassword.Length > MaxPasswordLength)
        {
            throw new BusinessRuleException(
                $"La nueva contraseña debe tener entre {MinPasswordLength} y {MaxPasswordLength} caracteres.");
        }

        if (string.Equals(request.CurrentPassword, request.NewPassword, StringComparison.Ordinal))
        {
            throw new BusinessRuleException(SamePasswordMessage);
        }

        user.PasswordHash = _passwordHasher.Hash(request.NewPassword);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private (AuthResponse Response, RefreshToken RefreshTokenEntity) IssueTokens(User user, DateTime utcNow)
    {
        var (accessToken, accessTokenExpiresAtUtc) = _jwtTokenGenerator.GenerateAccessToken(user);
        var (refreshToken, refreshTokenExpiresAtUtc) = _jwtTokenGenerator.GenerateRefreshToken();
        var refreshTokenHash = _jwtTokenGenerator.ComputeSha256Hash(refreshToken);

        var refreshTokenEntity = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = refreshTokenHash,
            CreatedAtUtc = utcNow,
            ExpiresAtUtc = refreshTokenExpiresAtUtc
        };

        var userInfo = new UserInfoDto(
            user.Id,
            user.FullName,
            user.Email,
            user.Role.ToString());

        var response = new AuthResponse(
            accessToken,
            accessTokenExpiresAtUtc,
            refreshToken,
            refreshTokenExpiresAtUtc,
            userInfo);

        return (response, refreshTokenEntity);
    }

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}
