using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Domain.Entities;
using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Infrastructure.Persistence.Seeding;

public sealed class AdminSeeder : IAdminSeeder
{
    private const string DefaultAdminFullName = "Administrador ResolveDesk";

    private readonly IUserRepository _userRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPasswordHasher _passwordHasher;
    private readonly TimeProvider _timeProvider;
    private readonly IOptions<SeedAdminOptions> _options;
    private readonly ILogger<AdminSeeder> _logger;

    public AdminSeeder(
        IUserRepository userRepository,
        IUnitOfWork unitOfWork,
        IPasswordHasher passwordHasher,
        TimeProvider timeProvider,
        IOptions<SeedAdminOptions> options,
        ILogger<AdminSeeder> logger)
    {
        _userRepository = userRepository ?? throw new ArgumentNullException(nameof(userRepository));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _passwordHasher = passwordHasher ?? throw new ArgumentNullException(nameof(passwordHasher));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var settings = _options.Value;

        if (string.IsNullOrWhiteSpace(settings.Email) || string.IsNullOrWhiteSpace(settings.Password))
        {
            _logger.LogInformation("SeedAdmin omitido: no se configuraron Email y Password en '{SectionName}'.", SeedAdminOptions.SectionName);
            return;
        }

        var normalizedEmail = settings.Email.Trim().ToLowerInvariant();

        if (await _userRepository.ExistsByNormalizedEmailAsync(normalizedEmail, cancellationToken))
        {
            _logger.LogInformation("SeedAdmin omitido: ya existe un usuario con el correo configurado.");
            return;
        }

        if (await _userRepository.CountActiveByRoleAsync(UserRole.Administrador, cancellationToken) > 0)
        {
            _logger.LogInformation("SeedAdmin omitido: ya existe al menos un administrador activo en el sistema.");
            return;
        }

        var fullName = string.IsNullOrWhiteSpace(settings.FullName)
            ? DefaultAdminFullName
            : settings.FullName.Trim();

        var adminUser = new User
        {
            Id = Guid.NewGuid(),
            FullName = fullName,
            Email = normalizedEmail,
            NormalizedEmail = normalizedEmail,
            PasswordHash = _passwordHasher.Hash(settings.Password),
            Role = UserRole.Administrador,
            IsActive = true,
            CreatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime
        };

        await _userRepository.AddAsync(adminUser, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("SeedAdmin completado: se creó el administrador inicial '{Email}'.", adminUser.Email);
    }
}
