using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using ResolveDesk.Application;
using ResolveDesk.Domain.Enums;
using ResolveDesk.Infrastructure;
using ResolveDesk.Infrastructure.Persistence.Seeding;
using ResolveDesk.Infrastructure.Security;
using ResolveDesk.WebAPI.Authorization;
using ResolveDesk.WebAPI.Middleware;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services
    .AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });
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
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "ResolveDesk.WebAPI" }))
   .WithName("HealthCheck");

app.MapControllers();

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
