using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Application.Options;
using ResolveDesk.Infrastructure.BackgroundServices;
using ResolveDesk.Infrastructure.Persistence;
using ResolveDesk.Infrastructure.Persistence.Repositories;
using ResolveDesk.Infrastructure.Persistence.Seeding;
using ResolveDesk.Infrastructure.Security;
using ResolveDesk.Infrastructure.Sla;
using ResolveDesk.Infrastructure.Storage;

namespace ResolveDesk.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("No se encontró la cadena de conexión 'DefaultConnection'.");

        services.AddDbContext<ResolveDeskDbContext>(options =>
            options.UseNpgsql(connectionString));

        services.AddSingleton(TimeProvider.System);

        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.Configure<SeedAdminOptions>(configuration.GetSection(SeedAdminOptions.SectionName));
        services.AddOptions<FileStorageOptions>().BindConfiguration(FileStorageOptions.SectionName);
        services.AddOptions<SlaMonitorOptions>()
            .BindConfiguration(SlaMonitorOptions.SectionName)
            .Validate(
                options => options.IntervalSeconds >= 1,
                "SlaMonitor:IntervalSeconds debe ser mayor o igual a 1.")
            .Validate(
                options => options.WarningThresholdPercent > 0.0 && options.WarningThresholdPercent < 100.0,
                "SlaMonitor:WarningThresholdPercent debe ser mayor que 0 y menor que 100.")
            .ValidateOnStart();
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<SlaMonitorOptions>>().Value);
        services.AddSingleton<IPasswordHasher, BCryptPasswordHasher>();
        services.AddSingleton<IJwtTokenGenerator, JwtTokenGenerator>();
        services.AddSingleton<IFileStorageService, LocalFileStorageService>();
        services.AddSingleton<ISlaNotificationDispatcher, LoggingSlaNotificationDispatcher>();
        services.AddHostedService<SlaMonitorBackgroundService>();

        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<ICategoryRepository, CategoryRepository>();
        services.AddScoped<ISlaPolicyRepository, SlaPolicyRepository>();
        services.AddScoped<ITicketRepository, TicketRepository>();
        services.AddScoped<ITicketCommentRepository, TicketCommentRepository>();
        services.AddScoped<ITicketAttachmentRepository, TicketAttachmentRepository>();
        services.AddScoped<ITicketFolioGenerator, TicketFolioGenerator>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IAdminSeeder, AdminSeeder>();

        return services;
    }
}
