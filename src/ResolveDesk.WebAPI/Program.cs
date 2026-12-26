using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using ResolveDesk.Application;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Domain.Enums;
using ResolveDesk.Infrastructure;
using ResolveDesk.Infrastructure.Persistence.Seeding;
using ResolveDesk.Infrastructure.Security;
using ResolveDesk.Infrastructure.Sla;
using ResolveDesk.WebAPI.Authorization;
using ResolveDesk.WebAPI.Middleware;
using ResolveDesk.WebAPI.Options;
using ResolveDesk.WebAPI.Realtime;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.Configure<CorsOptions>(builder.Configuration.GetSection(CorsOptions.SectionName));
var corsOptions = builder.Configuration.GetSection(CorsOptions.SectionName).Get<CorsOptions>() ?? new CorsOptions();
var allowedOrigins = corsOptions.AllowedOrigins
    .Where(origin => !string.IsNullOrWhiteSpace(origin))
    .Select(origin => origin.Trim())
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray();

builder.Services.AddCors(options =>
{
    options.AddPolicy(CorsOptions.FrontendPolicyName, policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy
                .WithOrigins(allowedOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod()
                .AllowCredentials();
        }
    });
});

builder.Services
    .AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

builder.Services
    .AddSignalR()
    .AddJsonProtocol(options =>
    {
        options.PayloadSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

builder.Services.AddSingleton<IUserIdProvider, SubClaimUserIdProvider>();
builder.Services.Replace(ServiceDescriptor.Singleton<ITicketRealtimeNotifier, SignalRTicketRealtimeNotifier>());
builder.Services.TryAddSingleton<LoggingSlaNotificationDispatcher>();
builder.Services.TryAddSingleton<SignalRSlaNotificationDispatcher>();
builder.Services.Replace(ServiceDescriptor.Singleton<ISlaNotificationDispatcher>(sp =>
    new CompositeSlaNotificationDispatcher(
        new ISlaNotificationDispatcher[]
        {
            sp.GetRequiredService<LoggingSlaNotificationDispatcher>(),
            sp.GetRequiredService<SignalRSlaNotificationDispatcher>()
        },
        sp.GetRequiredService<ILogger<CompositeSlaNotificationDispatcher>>())));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddOpenApi();

var jwtSection = builder.Configuration.GetSection(JwtOptions.SectionName);
var jwtIssuer = GetRequiredSetting(jwtSection, nameof(JwtOptions.Issuer), $"{JwtOptions.SectionName}:Issuer");
var jwtAudience = GetRequiredSetting(jwtSection, nameof(JwtOptions.Audience), $"{JwtOptions.SectionName}:Audience");
var jwtSigningKey = GetRequiredSetting(jwtSection, nameof(JwtOptions.SigningKey), $"{JwtOptions.SectionName}:SigningKey");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,
            ValidateAudience = true,
            ValidAudience = jwtAudience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSigningKey)),
            ClockSkew = TimeSpan.Zero,
            NameClaimType = JwtRegisteredClaimNames.Name,
            RoleClaimType = "role"
        };
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = SignalRJwtTokenExtractor.OnMessageReceived
        };
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(AuthorizationPolicies.AdminOnly, policy =>
        policy.RequireRole(UserRole.Administrador.ToString()))
    .AddPolicy(AuthorizationPolicies.AgentOrAdmin, policy =>
        policy.RequireRole(UserRole.Administrador.ToString(), UserRole.Agente.ToString()))
    .AddPolicy(AuthorizationPolicies.AuthenticatedUser, policy =>
        policy.RequireAuthenticatedUser());

var app = builder.Build();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseCors(CorsOptions.FrontendPolicyName);
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "ResolveDesk.WebAPI" }))
   .WithName("HealthCheck");

app.MapControllers();
app.MapHub<TicketHub>(SignalRJwtTokenExtractor.TicketHubPath);

await using (var scope = app.Services.CreateAsyncScope())
{
    var adminSeeder = scope.ServiceProvider.GetRequiredService<IAdminSeeder>();
    await adminSeeder.SeedAsync();
}

app.Run();

static string GetRequiredSetting(IConfiguration section, string key, string fullKey)
{
    var value = section[key];
    if (string.IsNullOrWhiteSpace(value))
    {
        throw new InvalidOperationException($"No se encontró la configuración requerida '{fullKey}'.");
    }

    return value;
}
