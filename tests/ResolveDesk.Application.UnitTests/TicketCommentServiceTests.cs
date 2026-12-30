using ResolveDesk.Application.DTOs.Tickets;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Application.Services;
using ResolveDesk.Domain.Entities;
using ResolveDesk.Domain.Enums;
using ResolveDesk.Domain.Exceptions;

namespace ResolveDesk.Application.UnitTests;

public sealed class TicketCommentServiceTests
{
    private readonly FakeTimeProvider _timeProvider = new(new DateTimeOffset(2026, 12, 21, 14, 0, 0, TimeSpan.Zero));
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly InMemoryTicketRepository _ticketRepository = new();
    private readonly InMemoryTicketCommentRepository _commentRepository = new();
    private readonly InMemoryUserRepository _userRepository = new();
    private readonly FakeTicketRealtimeNotifier _realtimeNotifier = new();
    private readonly TicketCommentService _sut;

    private readonly User _requester;
    private readonly User _otherRequester;
    private readonly User _agent;
    private readonly User _admin;
    private readonly Ticket _openTicket;

    public TicketCommentServiceTests()
    {
        _sut = new TicketCommentService(
            _ticketRepository,
            _commentRepository,
            _userRepository,
            _unitOfWork,
            _timeProvider,
            _realtimeNotifier);

        _requester = SeedUser("Solicitante Uno", "solicitante1@resolvedesk.local", UserRole.Solicitante);
        _otherRequester = SeedUser("Solicitante Dos", "solicitante2@resolvedesk.local", UserRole.Solicitante);
        _agent = SeedUser("Agente Soporte", "agente@resolvedesk.local", UserRole.Agente);
        _admin = SeedUser("Admin Sistema", "admin@resolvedesk.local", UserRole.Administrador);

        _openTicket = SeedTicket(_requester, TicketStatus.Nuevo);
    }

    [Fact]
    public async Task GetByTicketIdAsync_ForSolicitanteOwner_HidesInternalNotesInRepositoryQuery()
    {
        SeedComment(_openTicket.Id, _requester, "Comentario del solicitante", isInternalNote: false, minutesOffset: 1);
        SeedComment(_openTicket.Id, _agent, "Nota interna del agente", isInternalNote: true, minutesOffset: 2);
        SeedComment(_openTicket.Id, _agent, "Respuesta pública del agente", isInternalNote: false, minutesOffset: 3);

        var result = await _sut.GetByTicketIdAsync(_openTicket.Id, _requester.Id, UserRole.Solicitante);

        Assert.False(_commentRepository.LastIncludeInternalNotes);
        Assert.Equal(2, result.Count);
        Assert.DoesNotContain(result, c => c.IsInternalNote);
        Assert.Equal("Comentario del solicitante", result[0].Body);
        Assert.Equal("Respuesta pública del agente", result[1].Body);
    }

    [Theory]
    [InlineData(UserRole.Agente)]
    [InlineData(UserRole.Administrador)]
    public async Task GetByTicketIdAsync_ForAgentOrAdmin_IncludesInternalNotes(UserRole role)
    {
        var actor = role == UserRole.Agente ? _agent : _admin;
        SeedComment(_openTicket.Id, _requester, "Comentario público", isInternalNote: false, minutesOffset: 1);
        SeedComment(_openTicket.Id, _agent, "Nota interna secreta", isInternalNote: true, minutesOffset: 2);

        var result = await _sut.GetByTicketIdAsync(_openTicket.Id, actor.Id, role);

        Assert.True(_commentRepository.LastIncludeInternalNotes);
        Assert.Equal(2, result.Count);
        Assert.Contains(result, c => c.IsInternalNote && c.Body == "Nota interna secreta");
    }

    [Fact]
    public async Task GetByTicketIdAsync_ForSolicitanteOnForeignTicket_ThrowsForbiddenException()
    {
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            _sut.GetByTicketIdAsync(_openTicket.Id, _otherRequester.Id, UserRole.Solicitante));
    }

    [Fact]
    public async Task GetByTicketIdAsync_WhenTicketDoesNotExist_ThrowsNotFoundException()
    {
        await Assert.ThrowsAsync<NotFoundException>(() =>
            _sut.GetByTicketIdAsync(Guid.NewGuid(), _admin.Id, UserRole.Administrador));
    }

    [Fact]
    public async Task CreateAsync_SolicitanteOnForeignTicket_ThrowsForbiddenException()
    {
        var request = new CreateTicketCommentRequest("Intento en ticket ajeno", IsInternalNote: false);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            _sut.CreateAsync(_openTicket.Id, request, _otherRequester.Id, UserRole.Solicitante));

        Assert.Empty(_commentRepository.Comments);
        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task CreateAsync_SolicitanteAttemptingInternalNote_ThrowsForbiddenWithoutDowngrade()
    {
        var request = new CreateTicketCommentRequest("Intento nota interna", IsInternalNote: true);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            _sut.CreateAsync(_openTicket.Id, request, _requester.Id, UserRole.Solicitante));

        Assert.Empty(_commentRepository.Comments);
        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task CreateAsync_WhenTicketIsClosed_ThrowsBusinessRuleException()
    {
        var closedTicket = SeedTicket(_requester, TicketStatus.Cerrado);
        var request = new CreateTicketCommentRequest("Comentario en cerrado", IsInternalNote: false);

        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _sut.CreateAsync(closedTicket.Id, request, _agent.Id, UserRole.Agente));

        Assert.Empty(_commentRepository.Comments);
        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    [Theory]
    [InlineData(UserRole.Agente)]
    [InlineData(UserRole.Administrador)]
    public async Task CreateAsync_FirstPublicCommentByAgentOrAdmin_SetsFirstResponseAtUtcOnce(UserRole role)
    {
        var actor = role == UserRole.Agente ? _agent : _admin;
        var firstTime = _timeProvider.GetUtcNow().UtcDateTime;

        var firstComment = await _sut.CreateAsync(
            _openTicket.Id,
            new CreateTicketCommentRequest("  Primera respuesta pública  ", IsInternalNote: false),
            actor.Id,
            role);

        Assert.Equal("Primera respuesta pública", firstComment.Body);
        Assert.Equal(actor.FullName, firstComment.AuthorName);
        Assert.False(firstComment.IsInternalNote);
        Assert.Equal(firstTime, _openTicket.FirstResponseAtUtc);
        Assert.Equal(1, _unitOfWork.SaveChangesCallCount);

        _timeProvider.Advance(TimeSpan.FromMinutes(15));

        await _sut.CreateAsync(
            _openTicket.Id,
            new CreateTicketCommentRequest("Segunda respuesta pública", IsInternalNote: false),
            actor.Id,
            role);

        Assert.Equal(firstTime, _openTicket.FirstResponseAtUtc);
        Assert.Equal(2, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task CreateAsync_InternalNoteByAgentOrAdmin_DoesNotSetFirstResponseAtUtc()
    {
        var created = await _sut.CreateAsync(
            _openTicket.Id,
            new CreateTicketCommentRequest("Análisis interno", IsInternalNote: true),
            _agent.Id,
            UserRole.Agente);

        Assert.True(created.IsInternalNote);
        Assert.Null(_openTicket.FirstResponseAtUtc);
        Assert.Equal(1, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task CreateAsync_PublicCommentBySolicitante_DoesNotSetFirstResponseAtUtc()
    {
        var created = await _sut.CreateAsync(
            _openTicket.Id,
            new CreateTicketCommentRequest("Información adicional del cliente", IsInternalNote: false),
            _requester.Id,
            UserRole.Solicitante);

        Assert.False(created.IsInternalNote);
        Assert.Equal(_requester.FullName, created.AuthorName);
        Assert.Null(_openTicket.FirstResponseAtUtc);
        Assert.Equal(1, _unitOfWork.SaveChangesCallCount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("    ")]
    public async Task CreateAsync_EmptyOrWhitespaceBody_ThrowsBusinessRuleException(string invalidBody)
    {
        var request = new CreateTicketCommentRequest(invalidBody, IsInternalNote: false);

        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _sut.CreateAsync(_openTicket.Id, request, _requester.Id, UserRole.Solicitante));

        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task CreateAsync_BodyExceeds3000Characters_ThrowsBusinessRuleException()
    {
        var oversizedBody = new string('x', 3001);
        var request = new CreateTicketCommentRequest(oversizedBody, IsInternalNote: false);

        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _sut.CreateAsync(_openTicket.Id, request, _agent.Id, UserRole.Agente));

        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task CreateAsync_PublicComment_EmitsTicketCommentAddedEventWithIsInternalNoteFalse()
    {
        _openTicket.AssignedAgentId = _agent.Id;
        var request = new CreateTicketCommentRequest("Respuesta pública para el cliente", IsInternalNote: false);

        var created = await _sut.CreateAsync(_openTicket.Id, request, _agent.Id, UserRole.Agente);

        var commentEvent = Assert.Single(_realtimeNotifier.CommentAddedEvents);
        Assert.Equal(_openTicket.Id, commentEvent.TicketId);
        Assert.Equal(_openTicket.Folio, commentEvent.Folio);
        Assert.Equal(_openTicket.RequesterId, commentEvent.RequesterId);
        Assert.Equal(_agent.Id, commentEvent.AssignedAgentId);
        Assert.Equal(created, commentEvent.Comment);
        Assert.False(commentEvent.Comment.IsInternalNote);
        Assert.Equal(_timeProvider.GetUtcNow().UtcDateTime, commentEvent.OccurredAtUtc);
    }

    [Fact]
    public async Task CreateAsync_InternalNote_EmitsTicketCommentAddedEventWithIsInternalNoteTrueAndTicketMetadata()
    {
        _openTicket.AssignedAgentId = _agent.Id;
        var request = new CreateTicketCommentRequest("Nota interna de diagnóstico", IsInternalNote: true);

        var created = await _sut.CreateAsync(_openTicket.Id, request, _admin.Id, UserRole.Administrador);

        var commentEvent = Assert.Single(_realtimeNotifier.CommentAddedEvents);
        Assert.Equal(_openTicket.Id, commentEvent.TicketId);
        Assert.Equal(_openTicket.Folio, commentEvent.Folio);
        Assert.Equal(_openTicket.RequesterId, commentEvent.RequesterId);
        Assert.Equal(_agent.Id, commentEvent.AssignedAgentId);
        Assert.Equal(created, commentEvent.Comment);
        Assert.True(commentEvent.Comment.IsInternalNote);
        Assert.Equal(_timeProvider.GetUtcNow().UtcDateTime, commentEvent.OccurredAtUtc);
    }

    private User SeedUser(string fullName, string email, UserRole role)
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            FullName = fullName,
            Email = email,
            NormalizedEmail = email.ToLowerInvariant(),
            PasswordHash = "hash",
            Role = role,
            IsActive = true
        };
        _userRepository.Users.Add(user);
        return user;
    }

    private Ticket SeedTicket(User requester, TicketStatus status)
    {
        var ticket = new Ticket
        {
            Id = Guid.NewGuid(),
            Folio = $"TCK-2026-{_ticketRepository.Tickets.Count + 1:D4}",
            Title = "Ticket de prueba",
            Description = "Descripción de prueba",
            Status = status,
            Priority = TicketPriority.Media,
            CategoryId = 1,
            RequesterId = requester.Id,
            Requester = requester,
            CreatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime
        };
        _ticketRepository.Tickets.Add(ticket);
        return ticket;
    }

    private void SeedComment(Guid ticketId, User author, string body, bool isInternalNote, int minutesOffset)
    {
        _commentRepository.Comments.Add(new TicketComment
        {
            Id = Guid.NewGuid(),
            TicketId = ticketId,
            AuthorId = author.Id,
            Author = author,
            Body = body,
            IsInternalNote = isInternalNote,
            CreatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(minutesOffset)
        });
    }

    private sealed class FakeTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow;

        public FakeTimeProvider(DateTimeOffset initialUtcNow) => _utcNow = initialUtcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int SaveChangesCallCount { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveChangesCallCount++;
            return Task.FromResult(1);
        }

        public Task ExecuteInTransactionAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default) =>
            action(cancellationToken);

        public Task<TResult> ExecuteInTransactionAsync<TResult>(Func<CancellationToken, Task<TResult>> action, CancellationToken cancellationToken = default) =>
            action(cancellationToken);
    }

    private sealed class InMemoryTicketRepository : ITicketRepository
    {
        public List<Ticket> Tickets { get; } = [];

        public Task AddAsync(Ticket ticket, CancellationToken cancellationToken = default)
        {
            Tickets.Add(ticket);
            return Task.CompletedTask;
        }

        public Task<Ticket?> GetByIdAsync(Guid id, bool includeDetails = false, bool asNoTracking = false, CancellationToken cancellationToken = default) =>
            Task.FromResult(Tickets.FirstOrDefault(t => t.Id == id));

        public Task<Ticket?> GetByFolioAsync(string folio, bool includeDetails = true, CancellationToken cancellationToken = default) =>
            Task.FromResult(Tickets.FirstOrDefault(t => t.Folio == folio));

        public Task<(IReadOnlyList<Ticket> Items, int TotalCount)> GetPagedAsync(
            TicketStatus? status, TicketPriority? priority, int? categoryId, Guid? assignedAgentId,
            Guid? requesterId, string? search, int page, int pageSize, bool? unassignedOnly = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<(IReadOnlyList<Ticket>, int)>(([], 0));

        public Task<IReadOnlyList<TicketHistory>> GetHistoryAsync(Guid ticketId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<TicketHistory>>([]);

        public Task<IReadOnlyList<Guid>> GetActiveTicketIdsForSlaMonitoringAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Guid>>([]);

        public void AddHistoryEntries(IEnumerable<TicketHistory> entries) { }

        public void SetOriginalRowVersion(Ticket ticket, uint expectedRowVersion) { }
    }

    private sealed class InMemoryTicketCommentRepository : ITicketCommentRepository
    {
        public List<TicketComment> Comments { get; } = [];
        public bool? LastIncludeInternalNotes { get; private set; }

        public Task<IReadOnlyList<TicketComment>> GetByTicketIdAsync(
            Guid ticketId,
            bool includeInternalNotes,
            CancellationToken cancellationToken = default)
        {
            LastIncludeInternalNotes = includeInternalNotes;

            IEnumerable<TicketComment> query = Comments.Where(c => c.TicketId == ticketId);
            if (!includeInternalNotes)
            {
                query = query.Where(c => !c.IsInternalNote);
            }

            IReadOnlyList<TicketComment> result = query
                .OrderBy(c => c.CreatedAtUtc)
                .ThenBy(c => c.Id)
                .ToList();

            return Task.FromResult(result);
        }

        public Task AddAsync(TicketComment comment, CancellationToken cancellationToken = default)
        {
            Comments.Add(comment);
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryUserRepository : IUserRepository
    {
        public List<User> Users { get; } = [];

        public Task<IReadOnlyList<User>> GetAllAsync(UserRole? role = null, bool? isActive = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<User>>(Users);

        public Task<IReadOnlyList<User>> GetActiveByRolesAsync(
            IReadOnlyCollection<UserRole> roles,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<User>>(
                Users.Where(u => u.IsActive && roles.Contains(u.Role)).OrderBy(u => u.FullName).ThenBy(u => u.Email).ToList());

        public Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Users.FirstOrDefault(u => u.Id == id));

        public Task<User?> GetByNormalizedEmailAsync(string normalizedEmail, CancellationToken cancellationToken = default) =>
            Task.FromResult(Users.FirstOrDefault(u => u.NormalizedEmail == normalizedEmail));

        public Task<bool> ExistsByNormalizedEmailAsync(string normalizedEmail, CancellationToken cancellationToken = default) =>
            Task.FromResult(Users.Any(u => u.NormalizedEmail == normalizedEmail));

        public Task<int> CountActiveByRoleAsync(UserRole role, CancellationToken cancellationToken = default) =>
            Task.FromResult(Users.Count(u => u.Role == role && u.IsActive));

        public Task AddAsync(User user, CancellationToken cancellationToken = default)
        {
            Users.Add(user);
            return Task.CompletedTask;
        }
    }
}
