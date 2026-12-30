using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ResolveDesk.Application.DTOs.Common;
using ResolveDesk.Application.DTOs.Tickets;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.WebAPI.Authorization;

namespace ResolveDesk.WebAPI.Controllers;

[ApiController]
[Route("api/tickets")]
[Authorize(Policy = AuthorizationPolicies.AuthenticatedUser)]
public sealed class TicketsController : ControllerBase
{
    private readonly ITicketService _ticketService;

    public TicketsController(ITicketService ticketService)
    {
        _ticketService = ticketService ?? throw new ArgumentNullException(nameof(ticketService));
    }

    [HttpGet]
    [ProducesResponseType<PagedResult<TicketSummaryDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<PagedResult<TicketSummaryDto>>> GetPaged(
        [FromQuery] TicketFilterQuery query,
        CancellationToken cancellationToken = default)
    {
        var (actorUserId, actorRole) = User.GetCurrentActor();
        var result = await _ticketService.GetPagedAsync(query, actorUserId, actorRole, cancellationToken);
        return Ok(result);
    }

    [HttpGet("assignable-agents")]
    [Authorize(Policy = AuthorizationPolicies.AgentOrAdmin)]
    [ProducesResponseType<IReadOnlyList<AssignableAgentDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<AssignableAgentDto>>> GetAssignableAgents(
        CancellationToken cancellationToken = default)
    {
        var agents = await _ticketService.GetAssignableAgentsAsync(cancellationToken);
        return Ok(agents);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<TicketDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TicketDetailDto>> GetById(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var (actorUserId, actorRole) = User.GetCurrentActor();
        var ticket = await _ticketService.GetByIdAsync(id, actorUserId, actorRole, cancellationToken);
        return Ok(ticket);
    }

    [HttpGet("by-folio/{folio}")]
    [ProducesResponseType<TicketDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TicketDetailDto>> GetByFolio(
        string folio,
        CancellationToken cancellationToken = default)
    {
        var (actorUserId, actorRole) = User.GetCurrentActor();
        var ticket = await _ticketService.GetByFolioAsync(folio, actorUserId, actorRole, cancellationToken);
        return Ok(ticket);
    }

    [HttpGet("{id:guid}/history")]
    [ProducesResponseType<IReadOnlyList<TicketHistoryDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<TicketHistoryDto>>> GetHistory(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var (actorUserId, actorRole) = User.GetCurrentActor();
        var history = await _ticketService.GetHistoryAsync(id, actorUserId, actorRole, cancellationToken);
        return Ok(history);
    }

    [HttpPost]
    [ProducesResponseType<TicketDetailDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TicketDetailDto>> Create(
        [FromBody] CreateTicketRequest request,
        CancellationToken cancellationToken = default)
    {
        var (actorUserId, _) = User.GetCurrentActor();
        var created = await _ticketService.CreateAsync(request, actorUserId, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<TicketDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TicketDetailDto>> Update(
        Guid id,
        [FromBody] UpdateTicketRequest request,
        CancellationToken cancellationToken = default)
    {
        var (actorUserId, actorRole) = User.GetCurrentActor();
        var updated = await _ticketService.UpdateAsync(id, request, actorUserId, actorRole, cancellationToken);
        return Ok(updated);
    }

    [HttpPatch("{id:guid}/assign")]
    [Authorize(Policy = AuthorizationPolicies.AgentOrAdmin)]
    [ProducesResponseType<TicketDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TicketDetailDto>> Assign(
        Guid id,
        [FromBody] AssignTicketRequest request,
        CancellationToken cancellationToken = default)
    {
        var (actorUserId, actorRole) = User.GetCurrentActor();
        var updated = await _ticketService.AssignAsync(id, request, actorUserId, actorRole, cancellationToken);
        return Ok(updated);
    }

    [HttpPatch("{id:guid}/status")]
    [ProducesResponseType<TicketDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TicketDetailDto>> ChangeStatus(
        Guid id,
        [FromBody] ChangeTicketStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        var (actorUserId, actorRole) = User.GetCurrentActor();
        var updated = await _ticketService.ChangeStatusAsync(id, request, actorUserId, actorRole, cancellationToken);
        return Ok(updated);
    }
}
