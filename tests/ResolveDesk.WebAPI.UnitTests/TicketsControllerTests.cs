using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.JsonWebTokens;
using ResolveDesk.Application.DTOs.Common;
using ResolveDesk.Application.DTOs.Tickets;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Domain.Enums;
using ResolveDesk.WebAPI.Authorization;
using ResolveDesk.WebAPI.Controllers;

namespace ResolveDesk.WebAPI.UnitTests;

public sealed class TicketsControllerTests
{
    [Fact]
    public void GetAssignableAgents_HasExpectedRouteAndAgentOrAdminAuthorizationPolicy()
    {
        var controllerType = typeof(TicketsController);

        var routeAttribute = controllerType.GetCustomAttribute<RouteAttribute>();
        Assert.NotNull(routeAttribute);
        Assert.Equal("api/tickets", routeAttribute.Template);

        var method = controllerType.GetMethod(nameof(TicketsController.GetAssignableAgents));
        Assert.NotNull(method);

        var httpGet = method.GetCustomAttribute<HttpGetAttribute>();
        Assert.NotNull(httpGet);
        Assert.Equal("assignable-agents", httpGet.Template);

        var authorize = method.GetCustomAttribute<AuthorizeAttribute>();
        Assert.NotNull(authorize);
        Assert.Equal(AuthorizationPolicies.AgentOrAdmin, authorize.Policy);
    }

    [Fact]
    public async Task GetAssignableAgents_ReturnsOkWithAssignableAgentDtos()
    {
        IReadOnlyList<AssignableAgentDto> expectedAgents =
        [
            new AssignableAgentDto(Guid.NewGuid(), "Ana López", "ana@resolvedesk.local", UserRole.Agente),
            new AssignableAgentDto(Guid.NewGuid(), "Carlos Ruiz", "carlos@resolvedesk.local", UserRole.Administrador)
        ];

        var service = new StubTicketService(assignableAgents: expectedAgents);
        var controller = CreateControllerWithActor(service, Guid.NewGuid(), UserRole.Agente);
        using var cts = new CancellationTokenSource();

        var actionResult = await controller.GetAssignableAgents(cts.Token);

        var okResult = Assert.IsType<OkObjectResult>(actionResult.Result);
        Assert.Equal(StatusCodes.Status200OK, okResult.StatusCode);
        Assert.Same(expectedAgents, okResult.Value);
        Assert.Equal(cts.Token, service.LastCancellationToken);
    }

    [Fact]
    public async Task GetPaged_WithUnassignedOnlyQuery_ForwardsFilterAndActorToTicketService()
    {
        var actorId = Guid.NewGuid();
        var expectedPage = new PagedResult<TicketSummaryDto>([], Page: 1, PageSize: 20, TotalCount: 0, TotalPages: 0);
        var service = new StubTicketService(pagedResult: expectedPage);
        var controller = CreateControllerWithActor(service, actorId, UserRole.Agente);
        var query = new TicketFilterQuery(UnassignedOnly: true, Page: 1, PageSize: 20);
        using var cts = new CancellationTokenSource();

        var method = typeof(TicketsController).GetMethod(nameof(TicketsController.GetPaged));
        Assert.NotNull(method);
        var queryParameter = method.GetParameters()[0];
        Assert.NotNull(queryParameter.GetCustomAttribute<FromQueryAttribute>());

        var actionResult = await controller.GetPaged(query, cts.Token);

        var okResult = Assert.IsType<OkObjectResult>(actionResult.Result);
        Assert.Equal(StatusCodes.Status200OK, okResult.StatusCode);
        Assert.Same(expectedPage, okResult.Value);

        Assert.NotNull(service.LastQuery);
        Assert.True(service.LastQuery!.UnassignedOnly);
        Assert.Equal(actorId, service.LastActorUserId);
        Assert.Equal(UserRole.Agente, service.LastActorRole);
        Assert.Equal(cts.Token, service.LastCancellationToken);
    }

    private static TicketsController CreateControllerWithActor(
        ITicketService ticketService,
        Guid actorUserId,
        UserRole actorRole)
    {
        var identity = new ClaimsIdentity(
        [
            new Claim(JwtRegisteredClaimNames.Sub, actorUserId.ToString("D")),
            new Claim("role", actorRole.ToString())
        ], authenticationType: "Bearer");

        return new TicketsController(ticketService)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(identity)
                }
            }
        };
    }

    private sealed class StubTicketService : ITicketService
    {
        private readonly IReadOnlyList<AssignableAgentDto> _assignableAgents;
        private readonly PagedResult<TicketSummaryDto> _pagedResult;

        public StubTicketService(
            IReadOnlyList<AssignableAgentDto>? assignableAgents = null,
            PagedResult<TicketSummaryDto>? pagedResult = null)
        {
            _assignableAgents = assignableAgents ?? [];
            _pagedResult = pagedResult ?? new PagedResult<TicketSummaryDto>([], 1, 20, 0, 0);
        }

        public TicketFilterQuery? LastQuery { get; private set; }
        public Guid? LastActorUserId { get; private set; }
        public UserRole? LastActorRole { get; private set; }
        public CancellationToken LastCancellationToken { get; private set; }

        public Task<IReadOnlyList<AssignableAgentDto>> GetAssignableAgentsAsync(CancellationToken cancellationToken = default)
        {
            LastCancellationToken = cancellationToken;
            return Task.FromResult(_assignableAgents);
        }

        public Task<PagedResult<TicketSummaryDto>> GetPagedAsync(
            TicketFilterQuery query,
            Guid actorUserId,
            UserRole actorRole,
            CancellationToken cancellationToken = default)
        {
            LastQuery = query;
            LastActorUserId = actorUserId;
            LastActorRole = actorRole;
            LastCancellationToken = cancellationToken;
            return Task.FromResult(_pagedResult);
        }

        public Task<TicketDetailDto> CreateAsync(CreateTicketRequest request, Guid actorUserId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<TicketDetailDto> GetByIdAsync(Guid ticketId, Guid actorUserId, UserRole actorRole, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<TicketDetailDto> GetByFolioAsync(string folio, Guid actorUserId, UserRole actorRole, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<TicketHistoryDto>> GetHistoryAsync(Guid ticketId, Guid actorUserId, UserRole actorRole, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task EnsureCanAccessTicketAsync(Guid ticketId, Guid actorUserId, UserRole actorRole, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<TicketDetailDto> UpdateAsync(Guid ticketId, UpdateTicketRequest request, Guid actorUserId, UserRole actorRole, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<TicketDetailDto> AssignAsync(Guid ticketId, AssignTicketRequest request, Guid actorUserId, UserRole actorRole, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<TicketDetailDto> ChangeStatusAsync(Guid ticketId, ChangeTicketStatusRequest request, Guid actorUserId, UserRole actorRole, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
