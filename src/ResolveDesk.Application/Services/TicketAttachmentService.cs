using Microsoft.Extensions.Logging;
using ResolveDesk.Application.DTOs.Realtime;
using ResolveDesk.Application.DTOs.Tickets;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Domain.Entities;
using ResolveDesk.Domain.Enums;
using ResolveDesk.Domain.Exceptions;

namespace ResolveDesk.Application.Services;

public sealed class TicketAttachmentService : ITicketAttachmentService
{
    private readonly ITicketRepository _ticketRepository;
    private readonly ITicketAttachmentRepository _ticketAttachmentRepository;
    private readonly IUserRepository _userRepository;
    private readonly IFileStorageService _fileStorageService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<TicketAttachmentService> _logger;
    private readonly ITicketRealtimeNotifier _realtimeNotifier;

    public TicketAttachmentService(
        ITicketRepository ticketRepository,
        ITicketAttachmentRepository ticketAttachmentRepository,
        IUserRepository userRepository,
        IFileStorageService fileStorageService,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider,
        ILogger<TicketAttachmentService> logger,
        ITicketRealtimeNotifier realtimeNotifier)
    {
        _ticketRepository = ticketRepository ?? throw new ArgumentNullException(nameof(ticketRepository));
        _ticketAttachmentRepository = ticketAttachmentRepository ?? throw new ArgumentNullException(nameof(ticketAttachmentRepository));
        _userRepository = userRepository ?? throw new ArgumentNullException(nameof(userRepository));
        _fileStorageService = fileStorageService ?? throw new ArgumentNullException(nameof(fileStorageService));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _realtimeNotifier = realtimeNotifier ?? throw new ArgumentNullException(nameof(realtimeNotifier));
    }

    public async Task<IReadOnlyList<TicketAttachmentDto>> GetByTicketIdAsync(
        Guid ticketId,
        Guid actorUserId,
        UserRole actorRole,
        CancellationToken cancellationToken = default)
    {
        var ticket = await _ticketRepository.GetByIdAsync(
            ticketId,
            includeDetails: false,
            asNoTracking: true,
            cancellationToken)
            ?? throw new NotFoundException($"No se encontró el ticket con id '{ticketId}'.");

        EnsureCanAccessTicket(ticket, actorUserId, actorRole);

        var attachments = await _ticketAttachmentRepository.GetByTicketIdAsync(ticketId, cancellationToken);

        return attachments
            .Select(a => ToDto(a, a.UploadedBy?.FullName ?? string.Empty))
            .ToList();
    }

    public async Task<TicketAttachmentDto> UploadAsync(
        Guid ticketId,
        AttachmentUploadInput input,
        Guid actorUserId,
        UserRole actorRole,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var ticket = await _ticketRepository.GetByIdAsync(
            ticketId,
            includeDetails: false,
            asNoTracking: true,
            cancellationToken)
            ?? throw new NotFoundException($"No se encontró el ticket con id '{ticketId}'.");

        EnsureCanAccessTicket(ticket, actorUserId, actorRole);

        if (ticket.Status == TicketStatus.Cerrado)
        {
            throw new BusinessRuleException("No se pueden subir adjuntos a un ticket que se encuentra en estado Cerrado.");
        }

        var validatedFile = await AttachmentFileValidator.ValidateAsync(input, cancellationToken);

        var uploader = await _userRepository.GetByIdAsync(actorUserId, cancellationToken)
            ?? throw new NotFoundException($"No se encontró el usuario con id '{actorUserId}'.");

        string storagePath;
        await using (var validatedStream = new MemoryStream(validatedFile.Content, writable: false))
        {
            storagePath = await _fileStorageService.SaveAsync(
                ticket.Id,
                validatedFile.SafeExtension,
                validatedStream,
                cancellationToken);
        }

        TicketAttachmentDto createdAttachment;
        var uploadedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;

        try
        {
            var attachment = new TicketAttachment
            {
                TicketId = ticket.Id,
                UploadedById = actorUserId,
                FileName = validatedFile.SanitizedFileName,
                ContentType = validatedFile.NormalizedContentType,
                SizeBytes = validatedFile.SizeBytes,
                StoragePath = storagePath,
                UploadedAtUtc = uploadedAtUtc
            };

            await _ticketAttachmentRepository.AddAsync(attachment, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            createdAttachment = ToDto(attachment, uploader.FullName);
        }
        catch
        {
            try
            {
                await _fileStorageService.DeleteIfExistsAsync(storagePath, CancellationToken.None);
            }
            catch (Exception cleanupException)
            {
                _logger.LogError(
                    cleanupException,
                    "Error al eliminar el archivo huérfano '{StoragePath}' tras fallo en base de datos para el ticket '{TicketId}'.",
                    storagePath,
                    ticketId);
            }

            throw;
        }

        await _realtimeNotifier.NotifyTicketAttachmentUploadedAsync(
            new TicketAttachmentUploadedEvent(
                ticket.Id,
                ticket.Folio,
                ticket.RequesterId,
                ticket.AssignedAgentId,
                createdAttachment,
                uploadedAtUtc),
            cancellationToken);

        return createdAttachment;
    }

    public async Task<AttachmentDownloadResult> DownloadAsync(
        Guid ticketId,
        Guid attachmentId,
        Guid actorUserId,
        UserRole actorRole,
        CancellationToken cancellationToken = default)
    {
        var ticket = await _ticketRepository.GetByIdAsync(
            ticketId,
            includeDetails: false,
            asNoTracking: true,
            cancellationToken)
            ?? throw new NotFoundException($"No se encontró el ticket con id '{ticketId}'.");

        EnsureCanAccessTicket(ticket, actorUserId, actorRole);

        var attachment = await _ticketAttachmentRepository.GetByIdAndTicketIdAsync(
            ticketId,
            attachmentId,
            cancellationToken)
            ?? throw new NotFoundException(
                $"No se encontró el archivo adjunto con id '{attachmentId}' en el ticket '{ticketId}'.");

        var contentStream = await _fileStorageService.OpenReadAsync(attachment.StoragePath, cancellationToken)
            ?? throw new NotFoundException(
                $"No se encontró el archivo físico del adjunto con id '{attachmentId}'.");

        return new AttachmentDownloadResult(
            contentStream,
            attachment.FileName,
            attachment.ContentType,
            attachment.SizeBytes);
    }

    private static void EnsureCanAccessTicket(Ticket ticket, Guid actorUserId, UserRole actorRole)
    {
        if (actorRole == UserRole.Solicitante && ticket.RequesterId != actorUserId)
        {
            throw new ForbiddenException("No tienes permisos para acceder a los adjuntos de un ticket que no te pertenece.");
        }
    }

    private static TicketAttachmentDto ToDto(TicketAttachment attachment, string uploadedByName) =>
        new(
            attachment.Id,
            attachment.TicketId,
            attachment.UploadedById,
            uploadedByName,
            attachment.FileName,
            attachment.ContentType,
            attachment.SizeBytes,
            attachment.UploadedAtUtc);
}
