using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using ResolveDesk.Application;
using ResolveDesk.Application.DTOs.Dashboard;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Domain.Enums;
using ResolveDesk.Infrastructure;
using ResolveDesk.Infrastructure.Persistence;
using ResolveDesk.Infrastructure.Persistence.Repositories;
using ResolveDesk.WebAPI.Authorization;
using ResolveDesk.WebAPI.Controllers;

namespace ResolveDesk.WebAPI.UnitTests;

public sealed class DashboardControllerTests
{
    [Fact]
    public void DashboardController_HasExpectedApiRouteAndAgentOrAdminAuthorization()
    {
        var controllerType = typeof(DashboardController);

        Assert.NotNull(controllerType.GetCustomAttribute<ApiControllerAttribute>());

        var routeAttribute = controllerType.GetCustomAttribute<RouteAttribute>();
        Assert.NotNull(routeAttribute);
        Assert.Equal("api/dashboard", routeAttribute.Template);

        var authorizeAttribute = controllerType.GetCustomAttribute<AuthorizeAttribute>();
        Assert.NotNull(authorizeAttribute);
        Assert.Equal(AuthorizationPolicies.AgentOrAdmin, authorizeAttribute.Policy);

        var getMetricsMethod = controllerType.GetMethod(nameof(DashboardController.GetMetrics));
        Assert.NotNull(getMetricsMethod);

        var httpGetAttribute = getMetricsMethod.GetCustomAttribute<HttpGetAttribute>();
        Assert.NotNull(httpGetAttribute);
        Assert.Equal("metrics", httpGetAttribute.Template);
    }

    [Fact]
    public async Task GetMetrics_ForwardsParametersAndReturnsOkWithDto()
    {
        var expectedDto = CreateSampleDto();
        var fakeService = new FakeDashboardService(expectedDto);
        var controller = new DashboardController(fakeService);

        var fromUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var toUtc = new DateTime(2026, 12, 28, 0, 0, 0, DateTimeKind.Utc);
        using var cts = new CancellationTokenSource();

        var actionResult = await controller.GetMetrics(fromUtc, toUtc, atRiskLimit: 20, cts.Token);

        var okResult = Assert.IsType<OkObjectResult>(actionResult.Result);
        Assert.Equal(200, okResult.StatusCode);
        Assert.Same(expectedDto, okResult.Value);

        Assert.Equal(fromUtc, fakeService.LastFromUtc);
        Assert.Equal(toUtc, fakeService.LastToUtc);
        Assert.Equal(20, fakeService.LastAtRiskLimit);
        Assert.Equal(cts.Token, fakeService.LastCancellationToken);
    }

    [Fact]
    public void DependencyInjection_BuildsWithValidateScopesAndValidateOnBuild_AndResolvesDashboardServices()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=resolvedesk;Username=u;Password=p",
                ["ConnectionStrings:Redis"] = "localhost:6379",
                ["RedisCache:Enabled"] = "true",
                ["RedisCache:InstanceName"] = "resolvedesk:",
                ["RedisCache:DefaultCatalogTtlMinutes"] = "20",
                ["RedisCache:ConnectTimeoutMs"] = "2000",
                ["RedisCache:SyncTimeoutMs"] = "2000",
                ["SlaMonitor:Enabled"] = "true",
                ["SlaMonitor:IntervalSeconds"] = "60",
                ["SlaMonitor:WarningThresholdPercent"] = "80",
                ["FileStorage:RootPath"] = "storage/attachments",
                ["Jwt:Issuer"] = "ResolveDesk.Tests",
                ["Jwt:Audience"] = "ResolveDesk.Client",
                ["Jwt:SigningKey"] = "SuperSecretKeyForUnitTestingOnly1234567890!",
                ["Jwt:AccessTokenExpirationMinutes"] = "15",
                ["Jwt:RefreshTokenExpirationDays"] = "7"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddSingleton<IHostEnvironment>(new FakeHostEnvironment());
        services.AddLogging();
        services.AddApplication();
        services.AddInfrastructure(config);
        services.AddTransient<DashboardController>();

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

        Assert.IsType<NpgsqlConnectionFactory>(provider.GetRequiredService<IPostgresConnectionFactory>());

        using var scope = provider.CreateScope();
        Assert.IsType<DapperDashboardQueryRepository>(scope.ServiceProvider.GetRequiredService<IDashboardQueryRepository>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IDashboardService>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<DashboardController>());
    }

    private static DashboardMetricsDto CreateSampleDto()
    {
        var now = new DateTime(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc);
        return new DashboardMetricsDto(
            FromUtc: now.AddDays(-30),
            ToUtc: now,
            PreviousPeriodFromUtc: now.AddDays(-60),
            PreviousPeriodToUtc: now.AddDays(-30),
            GeneratedAtUtc: now,
            TotalTickets: 10,
            TicketsByStatus:
            [
                new TicketStatusCountDto(TicketStatus.Nuevo, 2),
                new TicketStatusCountDto(TicketStatus.Asignado, 1),
                new TicketStatusCountDto(TicketStatus.EnProgreso, 3),
                new TicketStatusCountDto(TicketStatus.EnEsperaCliente, 1),
                new TicketStatusCountDto(TicketStatus.Resuelto, 2),
                new TicketStatusCountDto(TicketStatus.Cerrado, 1)
            ],
            TicketsByPriority:
            [
                new TicketPriorityCountDto(TicketPriority.Baja, 2),
                new TicketPriorityCountDto(TicketPriority.Media, 4),
                new TicketPriorityCountDto(TicketPriority.Alta, 3),
                new TicketPriorityCountDto(TicketPriority.Critica, 1)
            ],
            SlaEvaluatedTickets: 10,
            SlaCompliantTickets: 9,
            SlaBreachedTickets: 1,
            SlaCompliancePercentage: 90.0,
            SlaTargetPercentage: 90.0,
            SlaBreachedPercentage: 10.0,
            AverageFirstResponseMinutes: 25.0,
            AverageResolutionHours: 3.5,
            PreviousPeriodAverageResolutionHours: 4.0,
            ResolutionHoursDelta: -0.5,
            ActiveTicketsTotal: 7,
            UnassignedActiveTicketsCount: 2,
            WorkloadByAgent: [],
            TicketsByCategory: [],
            SlaAtRiskTotalCount: 0,
            SlaAtRiskTickets: []);
    }

    private sealed class FakeDashboardService : IDashboardService
    {
        private readonly DashboardMetricsDto _response;

        public FakeDashboardService(DashboardMetricsDto response)
        {
            _response = response;
        }

        public DateTime? LastFromUtc { get; private set; }
        public DateTime? LastToUtc { get; private set; }
        public int LastAtRiskLimit { get; private set; }
        public CancellationToken LastCancellationToken { get; private set; }

        public Task<DashboardMetricsDto> GetMetricsAsync(
            DateTime? fromUtc,
            DateTime? toUtc,
            int atRiskLimit = 10,
            CancellationToken cancellationToken = default)
        {
            LastFromUtc = fromUtc;
            LastToUtc = toUtc;
            LastAtRiskLimit = atRiskLimit;
            LastCancellationToken = cancellationToken;
            return Task.FromResult(_response);
        }
    }

    private sealed class FakeHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "ResolveDesk.WebAPI.UnitTests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
