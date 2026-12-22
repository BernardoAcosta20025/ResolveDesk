using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ResolveDesk.Application.DTOs.Tickets;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Domain.Exceptions;
using ResolveDesk.WebAPI.Authorization;

namespace ResolveDesk.WebAPI.Controllers;

[ApiController]
[Route("api/tickets/{ticketId:guid}/attachments")]
[Authorize(Policy = AuthorizationPolicies.AuthenticatedUser)]
public sealed class TicketAttachmentsController : ControllerBase
{
    private const long MaxMultipartRequestBytes = 6_291_456; // 6 MB (5 MB archivo + margen multipart)

    private readonly ITicketAttachmentService _ticketAttachmentService;

    public TicketAttachmentsController(ITicketAttachmentService ticketAttachmentService)
    {
        _ticketAttachmentService = ticketAttachmentService ?? throw new ArgumentNullException(nameof(ticketAttachmentService));
    }

    [HttpGet]
    [ProducesResponseType<IReadOnlyList<TicketAttachmentDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<TicketAttachmentDto>>> GetByTicketId(
        Guid ticketId,
        CancellationToken cancellationToken = default)
    {
        var (actorUserId, actorRole) = User.GetCurrentActor();
        var attachments = await _ticketAttachmentService.GetByTicketIdAsync(
            ticketId,
            actorUserId,
            actorRole,
            cancellationToken);

        return Ok(attachments);
    }

    [HttpPost]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxMultipartRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxMultipartRequestBytes)]
    [ProducesResponseType<TicketAttachmentDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    public async Task<ActionResult<TicketAttachmentDto>> Upload(
        Guid ticketId,
        IFormFile? file,
        CancellationToken cancellationToken = default)
    {
        if (file is null)
        {
            throw new BusinessRuleException("El archivo adjunto es obligatorio.");
        }

        var (actorUserId, actorRole) = User.GetCurrentActor();

        await using var stream = file.OpenReadStream();
        var input = new AttachmentUploadInput(
            stream,
            file.FileName,
            file.ContentType,
            file.Length);

        var created = await _ticketAttachmentService.UploadAsync(
            ticketId,
            input,
            actorUserId,
            actorRole,
            cancellationToken);

        return CreatedAtAction(
            nameof(Download),
            new { ticketId, attachmentId = created.Id },
            created);
    }

    [HttpGet("{attachmentId:guid}/download")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Download(
        Guid ticketId,
        Guid attachmentId,
        CancellationToken cancellationToken = default)
    {
        var (actorUserId, actorRole) = User.GetCurrentActor();
        var result = await _ticketAttachmentService.DownloadAsync(
            ticketId,
            attachmentId,
            actorUserId,
            actorRole,
            cancellationToken);

        Response.Headers.XContentTypeOptions = "nosniff";
        return File(result.Content, result.ContentType, result.FileName);
    }
}
