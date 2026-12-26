using ResolveDesk.Application.DTOs.Realtime;
using ResolveDesk.Application.DTOs.Tickets;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Domain.Entities;
using ResolveDesk.Domain.Enums;
using ResolveDesk.Domain.Exceptions;

namespace ResolveDesk.Application.Services;

public sealed class TicketCommentService : ITicketCommentService
{
    private const int MaxBodyLength = 3000;

    private readonly ITicketRepository _ticketRepository;
    private readonly ITicketCommentRepository _ticketCommentRepository;
    private readonly IUserRepository _userRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;
    private readonly ITicketRealtimeNotifier _realtimeNotifier;

    public TicketCommentService(
        ITicketRepository ticketRepository,
        ITicketCommentRepository ticketCommentRepository,
        IUserRepository userRepository,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider,
        ITicketRealtimeNotifier realtimeNotifier)
    {
        _ticketRepository = ticketRepository ?? throw new ArgumentNullException(nameof(ticketRepository));
        _ticketCommentRepository = ticketCommentRepository ?? throw new ArgumentNullException(nameof(ticketCommentRepository));
        _userRepository = userRepository ?? throw new ArgumentNullException(nameof(userRepository));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _realtimeNotifier = realtimeNotifier ?? throw new ArgumentNullException(nameof(realtimeNotifier));
    }

    public async Task<IReadOnlyList<TicketCommentDto>> GetByTicketIdAsync(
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

        var includeInternalNotes = actorRole != UserRole.Solicitante;
        var comments = await _ticketCommentRepository.GetByTicketIdAsync(
            ticketId,
            includeInternalNotes,
            cancellationToken);

        return comments
            .Select(c => ToDto(c, c.Author?.FullName ?? string.Empty))
            .ToList();
    }

    public async Task<TicketCommentDto> CreateAsync(
        Guid ticketId,
        CreateTicketCommentRequest request,
        Guid actorUserId,
        UserRole actorRole,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var ticket = await _ticketRepository.GetByIdAsync(
            ticketId,
            includeDetails: false,
            asNoTracking: false,
            cancellationToken)
            ?? throw new NotFoundException($"No se encontró el ticket con id '{ticketId}'.");

        EnsureCanAccessTicket(ticket, actorUserId, actorRole);

        if (actorRole == UserRole.Solicitante && request.IsInternalNote)
        {
            throw new ForbiddenException("Un solicitante no tiene permisos para crear notas internas.");
        }

        if (ticket.Status == TicketStatus.Cerrado)
        {
            throw new BusinessRuleException("No se pueden agregar comentarios a un ticket que se encuentra en estado Cerrado.");
        }

        var trimmedBody = request.Body?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedBody))
        {
            throw new BusinessRuleException("El contenido del comentario es obligatorio.");
        }

        if (trimmedBody.Length > MaxBodyLength)
        {
            throw new BusinessRuleException($"El comentario no puede superar los {MaxBodyLength} caracteres.");
        }

        var author = await _userRepository.GetByIdAsync(actorUserId, cancellationToken)
            ?? throw new NotFoundException($"No se encontró el usuario con id '{actorUserId}'.");

        var now = _timeProvider.GetUtcNow().UtcDateTime;

        var comment = new TicketComment
        {
            TicketId = ticket.Id,
            AuthorId = actorUserId,
            Body = trimmedBody,
            IsInternalNote = request.IsInternalNote,
            CreatedAtUtc = now
        };

        if (actorRole is UserRole.Agente or UserRole.Administrador
            && !request.IsInternalNote
            && ticket.FirstResponseAtUtc is null)
        {
            ticket.FirstResponseAtUtc = now;
        }

        await _ticketCommentRepository.AddAsync(comment, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var createdComment = ToDto(comment, author.FullName);

        await _realtimeNotifier.NotifyTicketCommentAddedAsync(
            new TicketCommentAddedEvent(
                ticket.Id,
                ticket.Folio,
                ticket.RequesterId,
                ticket.AssignedAgentId,
                createdComment,
                now),
            cancellationToken);

        return createdComment;
    }

    private static void EnsureCanAccessTicket(Ticket ticket, Guid actorUserId, UserRole actorRole)
    {
        if (actorRole == UserRole.Solicitante && ticket.RequesterId != actorUserId)
        {
            throw new ForbiddenException("No tienes permisos para acceder a los comentarios de un ticket que no te pertenece.");
        }
    }

    private static TicketCommentDto ToDto(TicketComment comment, string authorName) =>
        new(
            comment.Id,
            comment.TicketId,
            comment.AuthorId,
            authorName,
            comment.Body,
            comment.IsInternalNote,
            comment.CreatedAtUtc);
}
