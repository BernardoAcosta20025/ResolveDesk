using ResolveDesk.Application.DTOs.Users;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Domain.Entities;
using ResolveDesk.Domain.Enums;
using ResolveDesk.Domain.Exceptions;

namespace ResolveDesk.Application.Services;

public sealed class UserAdminService : IUserAdminService
{
    private const int MinPasswordLength = 8;

    private readonly IUserRepository _userRepository;
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPasswordHasher _passwordHasher;
    private readonly TimeProvider _timeProvider;

    public UserAdminService(
        IUserRepository userRepository,
        IRefreshTokenRepository refreshTokenRepository,
        IUnitOfWork unitOfWork,
        IPasswordHasher passwordHasher,
        TimeProvider timeProvider)
    {
        _userRepository = userRepository ?? throw new ArgumentNullException(nameof(userRepository));
        _refreshTokenRepository = refreshTokenRepository ?? throw new ArgumentNullException(nameof(refreshTokenRepository));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _passwordHasher = passwordHasher ?? throw new ArgumentNullException(nameof(passwordHasher));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<IReadOnlyList<UserAdminDto>> GetAllAsync(
        UserRole? role = null,
        bool? isActive = null,
        CancellationToken cancellationToken = default)
    {
        if (role.HasValue && !Enum.IsDefined(role.Value))
        {
            throw new BusinessRuleException("El rol especificado no es válido.");
        }

        var users = await _userRepository.GetAllAsync(role, isActive, cancellationToken);
        return users.Select(ToDto).ToList();
    }

    public async Task<UserAdminDto> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var user = await _userRepository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException($"No se encontró el usuario con id '{id}'.");

        return ToDto(user);
    }

    public async Task<UserAdminDto> CreateAsync(
        CreateUserRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var trimmedFullName = request.FullName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedFullName))
        {
            throw new BusinessRuleException("El nombre completo es obligatorio.");
        }

        if (string.IsNullOrWhiteSpace(request.Email))
        {
            throw new BusinessRuleException("El correo electrónico es obligatorio.");
        }

        if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < MinPasswordLength)
        {
            throw new BusinessRuleException($"La contraseña debe tener al menos {MinPasswordLength} caracteres.");
        }

        if (!Enum.IsDefined(request.Role))
        {
            throw new BusinessRuleException("El rol especificado no es válido.");
        }

        var normalizedEmail = NormalizeEmail(request.Email);

        if (await _userRepository.ExistsByNormalizedEmailAsync(normalizedEmail, cancellationToken))
        {
            throw new ConflictException("Ya existe un usuario registrado con ese correo electrónico.");
        }

        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;

        var user = new User
        {
            Id = Guid.NewGuid(),
            FullName = trimmedFullName,
            Email = normalizedEmail,
            NormalizedEmail = normalizedEmail,
            PasswordHash = _passwordHasher.Hash(request.Password),
            Role = request.Role,
            IsActive = true,
            CreatedAtUtc = utcNow
        };

        await _userRepository.AddAsync(user, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return ToDto(user);
    }

    public async Task<UserAdminDto> UpdateRoleAsync(
        Guid id,
        UpdateUserRoleRequest request,
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!Enum.IsDefined(request.Role))
        {
            throw new BusinessRuleException("El rol especificado no es válido.");
        }

        if (id == actorUserId)
        {
            throw new ForbiddenException("Un administrador no puede cambiar su propio rol.");
        }

        var user = await _userRepository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException($"No se encontró el usuario con id '{id}'.");

        if (user.Role == request.Role)
        {
            return ToDto(user);
        }

        if (user.Role == UserRole.Administrador && user.IsActive && request.Role != UserRole.Administrador)
        {
            var activeAdminsCount = await _userRepository.CountActiveByRoleAsync(UserRole.Administrador, cancellationToken);
            if (activeAdminsCount <= 1)
            {
                throw new BusinessRuleException("No se puede degradar al último administrador activo del sistema.");
            }
        }

        user.Role = request.Role;

        await RevokeActiveRefreshTokensAsync(user.Id, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return ToDto(user);
    }

    public async Task<UserAdminDto> UpdateStatusAsync(
        Guid id,
        UpdateUserStatusRequest request,
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (id == actorUserId && !request.IsActive)
        {
            throw new ForbiddenException("Un administrador no puede desactivar su propia cuenta.");
        }

        var user = await _userRepository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException($"No se encontró el usuario con id '{id}'.");

        if (user.IsActive == request.IsActive)
        {
            return ToDto(user);
        }

        if (!request.IsActive && user.Role == UserRole.Administrador && user.IsActive)
        {
            var activeAdminsCount = await _userRepository.CountActiveByRoleAsync(UserRole.Administrador, cancellationToken);
            if (activeAdminsCount <= 1)
            {
                throw new BusinessRuleException("No se puede desactivar al último administrador activo del sistema.");
            }
        }

        user.IsActive = request.IsActive;

        if (!request.IsActive)
        {
            await RevokeActiveRefreshTokensAsync(user.Id, cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return ToDto(user);
    }

    private async Task RevokeActiveRefreshTokensAsync(Guid userId, CancellationToken cancellationToken)
    {
        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        var activeTokens = await _refreshTokenRepository.GetActiveByUserIdAsync(userId, utcNow, cancellationToken);

        foreach (var token in activeTokens)
        {
            token.RevokedAtUtc = utcNow;
        }
    }

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private static UserAdminDto ToDto(User user) =>
        new(
            user.Id,
            user.FullName,
            user.Email,
            user.Role.ToString(),
            user.IsActive,
            user.CreatedAtUtc);
}
