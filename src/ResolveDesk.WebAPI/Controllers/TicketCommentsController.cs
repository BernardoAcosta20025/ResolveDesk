using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ResolveDesk.Application.DTOs.Tickets;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.WebAPI.Authorization;

namespace ResolveDesk.WebAPI.Controllers;

[ApiController]
[Route("api/tickets/{ticketId:guid}/comments")]
[Authorize(Policy = AuthorizationPolicies.AuthenticatedUser)]
public sealed class TicketCommentsController : ControllerBase
{
    private readonly ITicketCommentService _ticketCommentService;

    public TicketCommentsController(ITicketCommentService ticketCommentService)
    {
        _ticketCommentService = ticketCommentService ?? throw new ArgumentNullException(nameof(ticketCommentService));
    }

    [HttpGet]
    [ProducesResponseType<IReadOnlyList<TicketCommentDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<TicketCommentDto>>> GetByTicketId(
        Guid ticketId,
        CancellationToken cancellationToken = default)
    {
        var (actorUserId, actorRole) = User.GetCurrentActor();
        var comments = await _ticketCommentService.GetByTicketIdAsync(
            ticketId,
            actorUserId,
            actorRole,
            cancellationToken);

        return Ok(comments);
    }

    [HttpPost]
    [ProducesResponseType<TicketCommentDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TicketCommentDto>> Create(
        Guid ticketId,
        [FromBody] CreateTicketCommentRequest request,
        CancellationToken cancellationToken = default)
    {
        var (actorUserId, actorRole) = User.GetCurrentActor();
        var created = await _ticketCommentService.CreateAsync(
            ticketId,
            request,
            actorUserId,
            actorRole,
            cancellationToken);

        return CreatedAtAction(nameof(GetByTicketId), new { ticketId }, created);
    }
}
