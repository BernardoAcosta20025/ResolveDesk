using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Application.Options;
using ResolveDesk.Application.Services;

namespace ResolveDesk.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.TryAddSingleton<SlaMonitorOptions>();
        services.TryAddSingleton<ITicketRealtimeNotifier, NullTicketRealtimeNotifier>();
        services.TryAddSingleton<ICacheService, NullCacheService>();

        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ICategoryService, CategoryService>();
        services.AddScoped<IUserAdminService, UserAdminService>();
        services.AddScoped<ISlaPolicyService, SlaPolicyService>();
        services.AddScoped<ITicketService, TicketService>();
        services.AddScoped<ITicketCommentService, TicketCommentService>();
        services.AddScoped<ITicketAttachmentService, TicketAttachmentService>();
        services.AddScoped<ISlaMonitorService, SlaMonitorService>();
        services.AddScoped<IDashboardService, DashboardService>();

        return services;
    }
}
