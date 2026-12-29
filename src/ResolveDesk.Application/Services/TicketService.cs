using ResolveDesk.Application.DTOs.Common;
using ResolveDesk.Application.DTOs.Realtime;
using ResolveDesk.Application.DTOs.Tickets;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Application.Options;
using ResolveDesk.Domain.Entities;
using ResolveDesk.Domain.Enums;
using ResolveDesk.Domain.Exceptions;
using ResolveDesk.Domain.Services;

namespace ResolveDesk.Application.Services;

public sealed class TicketService : ITicketService
{
    private const int MaxTitleLength = 200;
    private const int MaxDescriptionLength = 4000;
    private const int MaxHistoryValueLength = 500;
    private const int MaxPageSize = 100;

    private readonly TimeProvider _timeProvider;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ITicketFolioGenerator _folioGenerator;
    private readonly ITicketRepository _ticketRepository;
    private readonly ICategoryRepository _categoryRepository;
    private readonly ISlaPolicyRepository _slaPolicyRepository;
    private readonly IUserRepository _userRepository;
    private readonly ITicketRealtimeNotifier _realtimeNotifier;
    private readonly SlaMonitorOptions _slaMonitorOptions;

    public TicketService(
        TimeProvider timeProvider,
        IUnitOfWork unitOfWork,
        ITicketFolioGenerator folioGenerator,
        ITicketRepository ticketRepository,
        ICategoryRepository categoryRepository,
        ISlaPolicyRepository slaPolicyRepository,
        IUserRepository userRepository,
        ITicketRealtimeNotifier realtimeNotifier,
        SlaMonitorOptions? slaMonitorOptions = null)
    {
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _folioGenerator = folioGenerator ?? throw new ArgumentNullException(nameof(folioGenerator));
        _ticketRepository = ticketRepository ?? throw new ArgumentNullException(nameof(ticketRepository));
        _categoryRepository = categoryRepository ?? throw new ArgumentNullException(nameof(categoryRepository));
        _slaPolicyRepository = slaPolicyRepository ?? throw new ArgumentNullException(nameof(slaPolicyRepository));
        _userRepository = userRepository ?? throw new ArgumentNullException(nameof(userRepository));
        _realtimeNotifier = realtimeNotifier ?? throw new ArgumentNullException(nameof(realtimeNotifier));
        _slaMonitorOptions = slaMonitorOptions ?? new SlaMonitorOptions();
    }

    public async Task<TicketDetailDto> CreateAsync(
        CreateTicketRequest request,
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var (trimmedTitle, trimmedDescription) = ValidateTicketFields(
            request.Title,
            request.Description,
            request.CategoryId,
            request.Priority);

        var category = await GetActiveCategoryOrThrowAsync(request.CategoryId, cancellationToken);
        var requester = await _userRepository.GetByIdAsync(actorUserId, cancellationToken)
            ?? throw new NotFoundException($"No se encontró el usuario solicitante con id '{actorUserId}'.");

        var slaPolicy = await _slaPolicyRepository.GetActiveByPriorityAsync(request.Priority, cancellationToken);
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        DateTime? slaDueAtUtc = slaPolicy is not null
            ? now.AddMinutes(slaPolicy.ResolutionMinutes)
            : null;

        var createdTicket = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var folio = await _folioGenerator.GenerateNextFolioAsync(now.Year, ct);

            var ticket = new Ticket
            {
                Folio = folio,
                Title = trimmedTitle,
                Description = trimmedDescription,
                Status = TicketStatus.Nuevo,
                Priority = request.Priority,
                CategoryId = category.Id,
                RequesterId = actorUserId,
                CreatedAtUtc = now,
                SlaDueAtUtc = slaDueAtUtc,
                IsSlaBreached = false
            };

            await _ticketRepository.AddAsync(ticket, ct);

            var initialHistory = new TicketHistory
            {
                TicketId = ticket.Id,
                ChangedById = actorUserId,
                FieldName = "Status",
                OldValue = null,
                NewValue = TicketStatus.Nuevo.ToString(),
                ChangedAtUtc = now
            };

            _ticketRepository.AddHistoryEntries([initialHistory]);
            await _unitOfWork.SaveChangesAsync(ct);

            return ToDetailDto(ticket, category.Name, requester.FullName, assignedAgentName: null);
        }, cancellationToken);

        await _realtimeNotifier.NotifyTicketCreatedAsync(
            new TicketCreatedEvent(
                createdTicket,
                actorUserId,
                _timeProvider.GetUtcNow().UtcDateTime),
            cancellationToken);

        return createdTicket;
    }

    public async Task<PagedResult<TicketSummaryDto>> GetPagedAsync(
        TicketFilterQuery query,
        Guid actorUserId,
        UserRole actorRole,
        CancellationToken cancellationToken = default)
    {
        query ??= new TicketFilterQuery();

        if (query.Status.HasValue && !Enum.IsDefined(query.Status.Value))
        {
            throw new BusinessRuleException("El filtro de estado especificado no es válido.");
        }

        if (query.Priority.HasValue && !Enum.IsDefined(query.Priority.Value))
        {
            throw new BusinessRuleException("El filtro de prioridad especificado no es válido.");
        }

        if (query.UnassignedOnly == true && query.AssignedAgentId.HasValue)
        {
            throw new BusinessRuleException(
                "No se puede combinar el filtro de tickets sin asignar con un agente asignado específico.");
        }

        var page = query.Page < 1 ? 1 : query.Page;
        var pageSize = Math.Clamp(query.PageSize, 1, MaxPageSize);
        Guid? requesterFilter = actorRole == UserRole.Solicitante ? actorUserId : null;
        var search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim();

        var (items, totalCount) = await _ticketRepository.GetPagedAsync(
            query.Status,
            query.Priority,
            query.CategoryId,
            query.AssignedAgentId,
            requesterFilter,
            search,
            page,
            pageSize,
            query.UnassignedOnly,
            cancellationToken);

        var totalPages = totalCount == 0
            ? 0
            : (int)Math.Ceiling(totalCount / (double)pageSize);

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var dtos = items.Select(item => ToSummaryDto(item, now)).ToList();
        return new PagedResult<TicketSummaryDto>(dtos, page, pageSize, totalCount, totalPages);
    }

    public async Task<TicketDetailDto> GetByIdAsync(
        Guid ticketId,
        Guid actorUserId,
        UserRole actorRole,
        CancellationToken cancellationToken = default)
    {
        var ticket = await _ticketRepository.GetByIdAsync(
            ticketId,
            includeDetails: true,
            asNoTracking: true,
            cancellationToken)
            ?? throw new NotFoundException($"No se encontró el ticket con id '{ticketId}'.");

        EnsureCanReadTicket(ticket, actorUserId, actorRole);

        return ToDetailDto(ticket);
    }

    public async Task<TicketDetailDto> GetByFolioAsync(
        string folio,
        Guid actorUserId,
        UserRole actorRole,
        CancellationToken cancellationToken = default)
    {
        var trimmedFolio = folio?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedFolio))
        {
            throw new BusinessRuleException("El folio del ticket es obligatorio.");
        }

        var normalizedFolio = trimmedFolio.ToUpperInvariant();
        var ticket = await _ticketRepository.GetByFolioAsync(
            normalizedFolio,
            includeDetails: true,
            cancellationToken)
            ?? throw new NotFoundException($"No se encontró el ticket con folio '{normalizedFolio}'.");

        EnsureCanReadTicket(ticket, actorUserId, actorRole);

        return ToDetailDto(ticket);
    }

    public async Task<IReadOnlyList<TicketHistoryDto>> GetHistoryAsync(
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

        EnsureCanReadTicket(ticket, actorUserId, actorRole);

        var historyEntries = await _ticketRepository.GetHistoryAsync(ticketId, cancellationToken);

        return historyEntries
            .Select(entry => new TicketHistoryDto(
                entry.Id,
                entry.TicketId,
                entry.ChangedById,
                entry.ChangedBy?.FullName ?? string.Empty,
                entry.FieldName,
                entry.OldValue,
                entry.NewValue,
                entry.ChangedAtUtc))
            .ToList();
    }

    public async Task EnsureCanAccessTicketAsync(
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

        EnsureCanReadTicket(ticket, actorUserId, actorRole);
    }

    public async Task<TicketDetailDto> UpdateAsync(
        Guid ticketId,
        UpdateTicketRequest request,
        Guid actorUserId,
        UserRole actorRole,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var (trimmedTitle, trimmedDescription) = ValidateTicketFields(
            request.Title,
            request.Description,
            request.CategoryId,
            request.Priority);

        var ticket = await _ticketRepository.GetByIdAsync(
            ticketId,
            includeDetails: true,
            asNoTracking: false,
            cancellationToken)
            ?? throw new NotFoundException($"No se encontró el ticket con id '{ticketId}'.");

        if (actorRole == UserRole.Solicitante && ticket.RequesterId != actorUserId)
        {
            throw new ForbiddenException("No tienes permisos para modificar un ticket que no te pertenece.");
        }

        if (ticket.Status == TicketStatus.Cerrado)
        {
            throw new BusinessRuleException("No se puede editar un ticket que se encuentra en estado Cerrado.");
        }

        if (actorRole == UserRole.Solicitante && ticket.Status != TicketStatus.Nuevo)
        {
            throw new BusinessRuleException("Un solicitante solo puede editar tickets en estado Nuevo.");
        }

        EnsureRowVersionMatches(ticket, request.RowVersion);
        _ticketRepository.SetOriginalRowVersion(ticket, request.RowVersion);

        var categoryName = ticket.Category?.Name ?? string.Empty;
        if (ticket.CategoryId != request.CategoryId)
        {
            var newCategory = await GetActiveCategoryOrThrowAsync(request.CategoryId, cancellationToken);
            categoryName = newCategory.Name;
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var historyEntries = new List<TicketHistory>();

        if (!string.Equals(ticket.Title, trimmedTitle, StringComparison.Ordinal))
        {
            historyEntries.Add(CreateHistoryEntry(ticket.Id, actorUserId, "Title", ticket.Title, trimmedTitle, now));
            ticket.Title = trimmedTitle;
        }

        if (!string.Equals(ticket.Description, trimmedDescription, StringComparison.Ordinal))
        {
            historyEntries.Add(CreateHistoryEntry(ticket.Id, actorUserId, "Description", ticket.Description, trimmedDescription, now));
            ticket.Description = trimmedDescription;
        }

        if (ticket.CategoryId != request.CategoryId)
        {
            historyEntries.Add(CreateHistoryEntry(
                ticket.Id,
                actorUserId,
                "CategoryId",
                ticket.CategoryId.ToString(),
                request.CategoryId.ToString(),
                now));
            ticket.CategoryId = request.CategoryId;
        }

        if (ticket.Priority != request.Priority)
        {
            historyEntries.Add(CreateHistoryEntry(
                ticket.Id,
                actorUserId,
                "Priority",
                ticket.Priority.ToString(),
                request.Priority.ToString(),
                now));
            ticket.Priority = request.Priority;

            if (ticket.Status is not (TicketStatus.Resuelto or TicketStatus.Cerrado))
            {
                var slaPolicy = await _slaPolicyRepository.GetActiveByPriorityAsync(request.Priority, cancellationToken);
                ticket.SlaDueAtUtc = slaPolicy is not null
                    ? ticket.CreatedAtUtc
                        .AddMinutes(slaPolicy.ResolutionMinutes)
                        .AddSeconds(ticket.SlaAccumulatedPausedSeconds)
                    : null;

                var effectiveNow = ticket.SlaPausedAtUtc ?? now;
                if (!ticket.IsSlaBreached
                    && ticket.SlaDueAtUtc.HasValue
                    && effectiveNow > ticket.SlaDueAtUtc.Value)
                {
                    ticket.IsSlaBreached = true;
                    ticket.SlaBreachedAtUtc ??= effectiveNow;
                }

                if (!ticket.IsSlaBreached
                    && ticket.SlaWarningSentAtUtc.HasValue
                    && (!ticket.SlaDueAtUtc.HasValue
                        || SlaCalculator.CalculateConsumedPercentage(ticket, now) < _slaMonitorOptions.WarningThresholdPercent))
                {
                    ticket.SlaWarningSentAtUtc = null;
                }
            }
        }

        if (historyEntries.Count > 0)
        {
            _ticketRepository.AddHistoryEntries(historyEntries);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        var updatedTicket = ToDetailDto(
            ticket,
            categoryName,
            ticket.Requester?.FullName ?? string.Empty,
            ticket.AssignedAgent?.FullName);

        if (historyEntries.Count > 0)
        {
            var changedFields = historyEntries
                .Select(h => h.FieldName)
                .Distinct()
                .ToList();

            await _realtimeNotifier.NotifyTicketUpdatedAsync(
                new TicketUpdatedEvent(
                    updatedTicket,
                    changedFields,
                    actorUserId,
                    now),
                cancellationToken);
        }

        return updatedTicket;
    }

    public async Task<TicketDetailDto> AssignAsync(
        Guid ticketId,
        AssignTicketRequest request,
        Guid actorUserId,
        UserRole actorRole,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (actorRole == UserRole.Solicitante)
        {
            throw new ForbiddenException("Solo los agentes y administradores pueden asignar tickets.");
        }

        if (request.AgentId == Guid.Empty)
        {
            throw new BusinessRuleException("El identificador del agente destino es obligatorio.");
        }

        var ticket = await _ticketRepository.GetByIdAsync(
            ticketId,
            includeDetails: true,
            asNoTracking: false,
            cancellationToken)
            ?? throw new NotFoundException($"No se encontró el ticket con id '{ticketId}'.");

        if (ticket.Status == TicketStatus.Cerrado)
        {
            throw new BusinessRuleException("No se puede asignar un ticket que se encuentra en estado Cerrado.");
        }

        var targetAgent = await _userRepository.GetByIdAsync(request.AgentId, cancellationToken);
        if (targetAgent is null
            || !targetAgent.IsActive
            || targetAgent.Role is not (UserRole.Agente or UserRole.Administrador))
        {
            throw new BusinessRuleException(
                "El agente destino debe existir, estar activo y tener rol de Agente o Administrador.");
        }

        EnsureRowVersionMatches(ticket, request.RowVersion);
        _ticketRepository.SetOriginalRowVersion(ticket, request.RowVersion);

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var historyEntries = new List<TicketHistory>();
        var previousAgentId = ticket.AssignedAgentId;

        if (ticket.AssignedAgentId != targetAgent.Id)
        {
            historyEntries.Add(CreateHistoryEntry(
                ticket.Id,
                actorUserId,
                "AssignedAgentId",
                ticket.AssignedAgentId?.ToString(),
                targetAgent.Id.ToString(),
                now));
            ticket.AssignedAgentId = targetAgent.Id;
        }

        if (ticket.Status == TicketStatus.Nuevo)
        {
            historyEntries.Add(CreateHistoryEntry(
                ticket.Id,
                actorUserId,
                "Status",
                TicketStatus.Nuevo.ToString(),
                TicketStatus.Asignado.ToString(),
                now));
            ticket.Status = TicketStatus.Asignado;
            ticket.FirstResponseAtUtc ??= now;
        }

        if (historyEntries.Count > 0)
        {
            _ticketRepository.AddHistoryEntries(historyEntries);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        var updatedTicket = ToDetailDto(
            ticket,
            ticket.Category?.Name ?? string.Empty,
            ticket.Requester?.FullName ?? string.Empty,
            targetAgent.FullName);

        if (historyEntries.Count > 0)
        {
            await _realtimeNotifier.NotifyTicketAssignedAsync(
                new TicketAssignedEvent(
                    updatedTicket,
                    previousAgentId,
                    targetAgent.Id,
                    actorUserId,
                    now),
                cancellationToken);
        }

        return updatedTicket;
    }

    public async Task<IReadOnlyList<AssignableAgentDto>> GetAssignableAgentsAsync(
        CancellationToken cancellationToken = default)
    {
        var users = await _userRepository.GetActiveByRolesAsync(
            [UserRole.Agente, UserRole.Administrador],
            cancellationToken);

        return users
            .Where(u => u.IsActive && u.Role is UserRole.Agente or UserRole.Administrador)
            .OrderBy(u => u.FullName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(u => u.Email, StringComparer.OrdinalIgnoreCase)
            .Select(u => new AssignableAgentDto(u.Id, u.FullName, u.Email, u.Role))
            .ToList();
    }

    public async Task<TicketDetailDto> ChangeStatusAsync(
        Guid ticketId,
        ChangeTicketStatusRequest request,
        Guid actorUserId,
        UserRole actorRole,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var ticket = await _ticketRepository.GetByIdAsync(
            ticketId,
            includeDetails: true,
            asNoTracking: false,
            cancellationToken)
            ?? throw new NotFoundException($"No se encontró el ticket con id '{ticketId}'.");

        var isOwner = ticket.RequesterId == actorUserId;
        if (actorRole == UserRole.Solicitante && !isOwner)
        {
            throw new ForbiddenException("No tienes permisos para cambiar el estado de un ticket ajeno.");
        }

        EnsureRowVersionMatches(ticket, request.RowVersion);
        _ticketRepository.SetOriginalRowVersion(ticket, request.RowVersion);

        var previousStatus = ticket.Status;
        var targetStatus = request.TargetStatus;

        TicketStateMachine.EnsureCanTransition(previousStatus, targetStatus, actorRole, isOwner);

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var historyEntries = new List<TicketHistory>();
        var assignedAgentName = ticket.AssignedAgent?.FullName;

        if (previousStatus == TicketStatus.Nuevo
            && targetStatus == TicketStatus.EnProgreso
            && ticket.AssignedAgentId is null)
        {
            ticket.AssignedAgentId = actorUserId;
            historyEntries.Add(CreateHistoryEntry(
                ticket.Id,
                actorUserId,
                "AssignedAgentId",
                null,
                actorUserId.ToString(),
                now));

            var actorUser = await _userRepository.GetByIdAsync(actorUserId, cancellationToken);
            assignedAgentName = actorUser?.FullName;
        }

        if (targetStatus == TicketStatus.EnEsperaCliente)
        {
            ticket.SlaPausedAtUtc = now;
        }
        else if (previousStatus == TicketStatus.EnEsperaCliente && ticket.SlaPausedAtUtc.HasValue)
        {
            var pausedDuration = now - ticket.SlaPausedAtUtc.Value;
            if (pausedDuration > TimeSpan.Zero)
            {
                if (ticket.SlaDueAtUtc.HasValue)
                {
                    ticket.SlaDueAtUtc = ticket.SlaDueAtUtc.Value.Add(pausedDuration);
                }

                ticket.SlaAccumulatedPausedSeconds += SlaCalculator.CalculatePausedSeconds(
                    ticket.SlaPausedAtUtc.Value,
                    now);
            }

            ticket.SlaPausedAtUtc = null;
        }

        if (previousStatus == TicketStatus.Nuevo && ticket.FirstResponseAtUtc is null)
        {
            ticket.FirstResponseAtUtc = now;
        }

        if (targetStatus == TicketStatus.Resuelto)
        {
            ticket.ResolvedAtUtc = now;
        }
        else if (previousStatus == TicketStatus.Resuelto && targetStatus == TicketStatus.EnProgreso)
        {
            if (ticket.ResolvedAtUtc.HasValue)
            {
                var resolvedDuration = now - ticket.ResolvedAtUtc.Value;
                if (resolvedDuration > TimeSpan.Zero)
                {
                    if (ticket.SlaDueAtUtc.HasValue)
                    {
                        ticket.SlaDueAtUtc = ticket.SlaDueAtUtc.Value.Add(resolvedDuration);
                    }

                    ticket.SlaAccumulatedPausedSeconds += SlaCalculator.CalculatePausedSeconds(
                        ticket.ResolvedAtUtc.Value,
                        now);
                }
            }

            ticket.ResolvedAtUtc = null;
        }

        if (targetStatus == TicketStatus.Cerrado)
        {
            ticket.ClosedAtUtc = now;
        }

        var breachEvaluationTime = targetStatus == TicketStatus.Cerrado && ticket.ResolvedAtUtc.HasValue
            ? ticket.ResolvedAtUtc.Value
            : now;

        if (ticket.SlaDueAtUtc.HasValue && breachEvaluationTime > ticket.SlaDueAtUtc.Value)
        {
            ticket.IsSlaBreached = true;
            ticket.SlaBreachedAtUtc ??= breachEvaluationTime;
        }

        ticket.Status = targetStatus;
        historyEntries.Add(CreateHistoryEntry(
            ticket.Id,
            actorUserId,
            "Status",
            previousStatus.ToString(),
            targetStatus.ToString(),
            now));

        _ticketRepository.AddHistoryEntries(historyEntries);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var updatedTicket = ToDetailDto(
            ticket,
            ticket.Category?.Name ?? string.Empty,
            ticket.Requester?.FullName ?? string.Empty,
            assignedAgentName);

        await _realtimeNotifier.NotifyTicketStatusChangedAsync(
            new TicketStatusChangedEvent(
                updatedTicket,
                previousStatus,
                targetStatus,
                actorUserId,
                now),
            cancellationToken);

        return updatedTicket;
    }

    private async Task<Category> GetActiveCategoryOrThrowAsync(int categoryId, CancellationToken cancellationToken)
    {
        var category = await _categoryRepository.GetByIdAsync(categoryId, cancellationToken)
            ?? throw new NotFoundException($"No se encontró la categoría con id {categoryId}.");

        if (!category.IsActive)
        {
            throw new BusinessRuleException($"La categoría '{category.Name}' no está activa.");
        }

        return category;
    }

    private static (string TrimmedTitle, string TrimmedDescription) ValidateTicketFields(
        string? title,
        string? description,
        int categoryId,
        TicketPriority priority)
    {
        var trimmedTitle = title?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedTitle))
        {
            throw new BusinessRuleException("El título del ticket es obligatorio.");
        }

        if (trimmedTitle.Length > MaxTitleLength)
        {
            throw new BusinessRuleException($"El título del ticket no puede superar los {MaxTitleLength} caracteres.");
        }

        var trimmedDescription = description?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedDescription))
        {
            throw new BusinessRuleException("La descripción del ticket es obligatoria.");
        }

        if (trimmedDescription.Length > MaxDescriptionLength)
        {
            throw new BusinessRuleException(
                $"La descripción del ticket no puede superar los {MaxDescriptionLength} caracteres.");
        }

        if (categoryId <= 0)
        {
            throw new BusinessRuleException("La categoría del ticket debe ser un identificador válido mayor que cero.");
        }

        if (!Enum.IsDefined(priority))
        {
            throw new BusinessRuleException("La prioridad especificada no es válida.");
        }

        return (trimmedTitle, trimmedDescription);
    }

    private static void EnsureCanReadTicket(Ticket ticket, Guid actorUserId, UserRole actorRole)
    {
        if (actorRole == UserRole.Solicitante && ticket.RequesterId != actorUserId)
        {
            throw new ForbiddenException("No tienes permisos para consultar un ticket que no te pertenece.");
        }
    }

    private static void EnsureRowVersionMatches(Ticket ticket, uint expectedRowVersion)
    {
        if (ticket.RowVersion != expectedRowVersion)
        {
            throw new ConflictException(
                "El ticket fue modificado por otro usuario. Recarga el registro e intenta nuevamente.");
        }
    }

    private static TicketHistory CreateHistoryEntry(
        Guid ticketId,
        Guid changedById,
        string fieldName,
        string? oldValue,
        string? newValue,
        DateTime changedAtUtc) =>
        new()
        {
            TicketId = ticketId,
            ChangedById = changedById,
            FieldName = fieldName,
            OldValue = TruncateHistoryValue(oldValue),
            NewValue = TruncateHistoryValue(newValue),
            ChangedAtUtc = changedAtUtc
        };

    private static string? TruncateHistoryValue(string? value)
    {
        if (value is null || value.Length <= MaxHistoryValueLength)
        {
            return value;
        }

        return value[..MaxHistoryValueLength];
    }

    private TicketSummaryDto ToSummaryDto(Ticket ticket, DateTime utcNow) =>
        new(
            ticket.Id,
            ticket.Folio,
            ticket.Title,
            ticket.Status,
            ticket.Priority,
            ticket.CategoryId,
            ticket.Category?.Name ?? string.Empty,
            ticket.RequesterId,
            ticket.Requester?.FullName ?? string.Empty,
            ticket.AssignedAgentId,
            ticket.AssignedAgent?.FullName,
            ticket.CreatedAtUtc,
            ticket.SlaDueAtUtc,
            ticket.SlaPausedAtUtc,
            ticket.SlaAccumulatedPausedSeconds,
            ticket.SlaWarningSentAtUtc,
            ticket.SlaBreachedAtUtc,
            ticket.IsSlaBreached,
            SlaCalculator.EvaluateStatus(ticket, utcNow, _slaMonitorOptions.WarningThresholdPercent),
            ticket.RowVersion);

    private TicketDetailDto ToDetailDto(Ticket ticket) =>
        ToDetailDto(
            ticket,
            ticket.Category?.Name ?? string.Empty,
            ticket.Requester?.FullName ?? string.Empty,
            ticket.AssignedAgent?.FullName);

    private TicketDetailDto ToDetailDto(
        Ticket ticket,
        string categoryName,
        string requesterName,
        string? assignedAgentName) =>
        new(
            ticket.Id,
            ticket.Folio,
            ticket.Title,
            ticket.Description,
            ticket.Status,
            ticket.Priority,
            ticket.CategoryId,
            categoryName,
            ticket.RequesterId,
            requesterName,
            ticket.AssignedAgentId,
            assignedAgentName,
            ticket.CreatedAtUtc,
            ticket.FirstResponseAtUtc,
            ticket.ResolvedAtUtc,
            ticket.ClosedAtUtc,
            ticket.SlaDueAtUtc,
            ticket.SlaPausedAtUtc,
            ticket.SlaAccumulatedPausedSeconds,
            ticket.SlaWarningSentAtUtc,
            ticket.SlaBreachedAtUtc,
            ticket.IsSlaBreached,
            SlaCalculator.EvaluateStatus(
                ticket,
                _timeProvider.GetUtcNow().UtcDateTime,
                _slaMonitorOptions.WarningThresholdPercent),
            ticket.RowVersion);
}
