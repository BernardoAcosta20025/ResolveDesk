using Microsoft.Extensions.DependencyInjection;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Application.Services;

namespace ResolveDesk.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ICategoryService, CategoryService>();
        services.AddScoped<IUserAdminService, UserAdminService>();
        services.AddScoped<ISlaPolicyService, SlaPolicyService>();
        services.AddScoped<ITicketService, TicketService>();

        return services;
    }
}
