using System.Text;
using Microsoft.Extensions.Logging;
using ResolveDesk.Application.DTOs.Tickets;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Application.Services;
using ResolveDesk.Domain.Entities;
using ResolveDesk.Domain.Enums;
using ResolveDesk.Domain.Exceptions;

namespace ResolveDesk.Application.UnitTests;

public sealed class TicketAttachmentServiceTests
{
    private readonly FakeTimeProvider _timeProvider = new(new DateTimeOffset(2026, 12, 21, 15, 0, 0, TimeSpan.Zero));
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly InMemoryTicketRepository _ticketRepository = new();
    private readonly InMemoryTicketAttachmentRepository _attachmentRepository = new();
    private readonly InMemoryUserRepository _userRepository = new();
    private readonly FakeFileStorageService _fileStorage = new();
    private readonly RecordingLogger<TicketAttachmentService> _logger = new();
    private readonly FakeTicketRealtimeNotifier _realtimeNotifier = new();
    private readonly TicketAttachmentService _sut;

    private readonly User _requester;
    private readonly User _otherRequester;
    private readonly User _agent;
    private readonly Ticket _openTicket;
    private readonly Ticket _otherTicket;

    public TicketAttachmentServiceTests()
    {
        _sut = new TicketAttachmentService(
            _ticketRepository,
            _attachmentRepository,
            _userRepository,
            _fileStorage,
            _unitOfWork,
            _timeProvider,
            _logger,
            _realtimeNotifier);

        _requester = SeedUser("Solicitante Uno", "solicitante1@resolvedesk.local", UserRole.Solicitante);
        _otherRequester = SeedUser("Solicitante Dos", "solicitante2@resolvedesk.local", UserRole.Solicitante);
        _agent = SeedUser("Agente Soporte", "agente@resolvedesk.local", UserRole.Agente);

        _openTicket = SeedTicket(_requester, TicketStatus.EnProgreso);
        _otherTicket = SeedTicket(_otherRequester, TicketStatus.Nuevo);
    }

    [Fact]
    public async Task UploadAsync_ValidPdf_SavesInStoragePersistsMetadataAndDoesNotExposeStoragePath()
    {
        var pdfBytes = "%PDF-1.7 evidencia"u8.ToArray();
        using var stream = new MemoryStream(pdfBytes);
        var input = new AttachmentUploadInput(stream, "../../carpeta/evidencia.PDF", "application/pdf", pdfBytes.LongLength);

        var dto = await _sut.UploadAsync(_openTicket.Id, input, _requester.Id, UserRole.Solicitante);

        Assert.Equal(_openTicket.Id, dto.TicketId);
        Assert.Equal(_requester.Id, dto.UploadedById);
        Assert.Equal(_requester.FullName, dto.UploadedByName);
        Assert.Equal("evidencia.pdf", dto.FileName);
        Assert.Equal("application/pdf", dto.ContentType);
        Assert.Equal(pdfBytes.LongLength, dto.SizeBytes);
        Assert.Equal(_timeProvider.GetUtcNow().UtcDateTime, dto.UploadedAtUtc);
        Assert.Null(typeof(TicketAttachmentDto).GetProperty("StoragePath"));

        Assert.Equal(1, _fileStorage.SaveCallCount);
        Assert.Equal(1, _unitOfWork.SaveChangesCallCount);

        var persisted = Assert.Single(_attachmentRepository.Attachments);
        Assert.Equal(dto.Id, persisted.Id);
        Assert.Equal("evidencia.pdf", persisted.FileName);
        Assert.StartsWith($"{_openTicket.Id:N}/", persisted.StoragePath, StringComparison.Ordinal);
        Assert.EndsWith(".pdf", persisted.StoragePath, StringComparison.Ordinal);
        Assert.True(_fileStorage.StoredFiles.ContainsKey(persisted.StoragePath));
    }

    [Fact]
    public async Task UploadAsync_FileExceeds5Mb_ThrowsPayloadTooLargeWithoutTouchingStorageOrDb()
    {
        var oversized = new byte[AttachmentFileValidator.MaxFileSizeBytes + 1];
        oversized[0] = (byte)'%';
        oversized[1] = (byte)'P';
        oversized[2] = (byte)'D';
        oversized[3] = (byte)'F';
        oversized[4] = (byte)'-';

        using var stream = new MemoryStream(oversized);
        var input = new AttachmentUploadInput(stream, "grande.pdf", "application/pdf", DeclaredLength: null);

        await Assert.ThrowsAsync<PayloadTooLargeException>(() =>
            _sut.UploadAsync(_openTicket.Id, input, _requester.Id, UserRole.Solicitante));

        Assert.Equal(0, _fileStorage.SaveCallCount);
        Assert.Empty(_attachmentRepository.Attachments);
        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task UploadAsync_WhenTicketIsClosed_ThrowsBusinessRuleExceptionWithoutTouchingStorageOrDb()
    {
        var closedTicket = SeedTicket(_requester, TicketStatus.Cerrado);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("log"));
        var input = new AttachmentUploadInput(stream, "log.txt", "text/plain", 3);

        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _sut.UploadAsync(closedTicket.Id, input, _agent.Id, UserRole.Agente));

        Assert.Equal(0, _fileStorage.SaveCallCount);
        Assert.Empty(_attachmentRepository.Attachments);
        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task Solicitante_CannotUploadListOrDownloadOnForeignTicket()
    {
        var foreignAttachment = SeedAttachment(_otherTicket.Id, _otherRequester, "secreto.txt", "text/plain", Encoding.UTF8.GetBytes("privado"));

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("contenido"));
        var uploadInput = new AttachmentUploadInput(stream, "nota.txt", "text/plain", 9);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            _sut.UploadAsync(_otherTicket.Id, uploadInput, _requester.Id, UserRole.Solicitante));

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            _sut.GetByTicketIdAsync(_otherTicket.Id, _requester.Id, UserRole.Solicitante));

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            _sut.DownloadAsync(_otherTicket.Id, foreignAttachment.Id, _requester.Id, UserRole.Solicitante));

        Assert.Equal(0, _fileStorage.SaveCallCount);
    }

    [Fact]
    public async Task UploadAsync_WhenSaveChangesFails_ExecutesCompensatingDeleteAndRethrowsOriginalException()
    {
        var dbFailure = new InvalidOperationException("Error simulado de PostgreSQL");
        _unitOfWork.SaveChangesException = dbFailure;

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("evidencia texto"));
        var input = new AttachmentUploadInput(stream, "evidencia.txt", "text/plain", 15);

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _sut.UploadAsync(_openTicket.Id, input, _requester.Id, UserRole.Solicitante));

        Assert.Same(dbFailure, thrown);
        Assert.Equal(1, _fileStorage.SaveCallCount);
        var deletedPath = Assert.Single(_fileStorage.DeletedPaths);
        Assert.Equal(_fileStorage.LastSavedPath, deletedPath);
        Assert.Empty(_fileStorage.StoredFiles);
    }

    [Fact]
    public async Task UploadAsync_WhenSaveChangesAndCompensatingDeleteBothFail_LogsErrorAndRethrowsOriginalException()
    {
        var dbFailure = new InvalidOperationException("Error original de BD");
        _unitOfWork.SaveChangesException = dbFailure;
        _fileStorage.DeleteException = new IOException("Disco no disponible");

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("evidencia texto"));
        var input = new AttachmentUploadInput(stream, "evidencia.txt", "text/plain", 15);

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _sut.UploadAsync(_openTicket.Id, input, _requester.Id, UserRole.Solicitante));

        Assert.Same(dbFailure, thrown);
        Assert.Single(_fileStorage.DeletedPaths);
        Assert.Contains(_logger.Entries, e => e.Level == LogLevel.Error);
    }

    [Fact]
    public async Task DownloadAsync_WhenAttachmentBelongsToAnotherTicket_ThrowsNotFoundExceptionAntiIdor()
    {
        var foreignAttachment = SeedAttachment(_otherTicket.Id, _otherRequester, "ajeno.txt", "text/plain", Encoding.UTF8.GetBytes("ajeno"));

        await Assert.ThrowsAsync<NotFoundException>(() =>
            _sut.DownloadAsync(_openTicket.Id, foreignAttachment.Id, _agent.Id, UserRole.Agente));

        Assert.Equal(0, _fileStorage.OpenReadCallCount);
    }

    [Fact]
    public async Task DownloadAsync_WhenPhysicalFileIsMissing_ThrowsNotFoundException()
    {
        var attachment = SeedAttachment(_openTicket.Id, _requester, "faltante.txt", "text/plain", Encoding.UTF8.GetBytes("x"));
        _fileStorage.StoredFiles.Remove(attachment.StoragePath);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            _sut.DownloadAsync(_openTicket.Id, attachment.Id, _requester.Id, UserRole.Solicitante));

        Assert.Equal(1, _fileStorage.OpenReadCallCount);
    }

    [Fact]
    public async Task DownloadAsync_ValidOwnedAttachment_ReturnsStreamAndMetadata()
    {
        var payload = Encoding.UTF8.GetBytes("contenido descargable");
        var attachment = SeedAttachment(_openTicket.Id, _requester, "diagnostico.txt", "text/plain", payload);

        var result = await _sut.DownloadAsync(_openTicket.Id, attachment.Id, _requester.Id, UserRole.Solicitante);

        await using var contentStream = result.Content;
        using var copy = new MemoryStream();
        await contentStream.CopyToAsync(copy);

        Assert.Equal("diagnostico.txt", result.FileName);
        Assert.Equal("text/plain", result.ContentType);
        Assert.Equal(payload.LongLength, result.SizeBytes);
        Assert.Equal(payload, copy.ToArray());
    }

    [Fact]
    public async Task GetByTicketIdAsync_ValidActor_ReturnsOrderedAttachments()
    {
        SeedAttachment(_openTicket.Id, _requester, "primero.txt", "text/plain", Encoding.UTF8.GetBytes("1"), minutesOffset: 1);
        SeedAttachment(_openTicket.Id, _agent, "segundo.txt", "text/plain", Encoding.UTF8.GetBytes("22"), minutesOffset: 2);

        var list = await _sut.GetByTicketIdAsync(_openTicket.Id, _requester.Id, UserRole.Solicitante);

        Assert.Equal(2, list.Count);
        Assert.Equal("primero.txt", list[0].FileName);
        Assert.Equal(_requester.FullName, list[0].UploadedByName);
        Assert.Equal("segundo.txt", list[1].FileName);
        Assert.Equal(_agent.FullName, list[1].UploadedByName);
    }

    [Fact]
    public async Task UploadAsync_ValidFile_EmitsTicketAttachmentUploadedEventWithTicketMetadata()
    {
        _openTicket.AssignedAgentId = _agent.Id;
        var payload = Encoding.UTF8.GetBytes("evidencia técnica");
        using var stream = new MemoryStream(payload);
        var input = new AttachmentUploadInput(stream, "evidencia.txt", "text/plain", payload.LongLength);

        var uploaded = await _sut.UploadAsync(_openTicket.Id, input, _requester.Id, UserRole.Solicitante);

        var attachmentEvent = Assert.Single(_realtimeNotifier.AttachmentUploadedEvents);
        Assert.Equal(_openTicket.Id, attachmentEvent.TicketId);
        Assert.Equal(_openTicket.Folio, attachmentEvent.Folio);
        Assert.Equal(_openTicket.RequesterId, attachmentEvent.RequesterId);
        Assert.Equal(_agent.Id, attachmentEvent.AssignedAgentId);
        Assert.Equal(uploaded, attachmentEvent.Attachment);
        Assert.Equal(_timeProvider.GetUtcNow().UtcDateTime, attachmentEvent.OccurredAtUtc);
    }

    [Fact]
    public async Task UploadAsync_WhenRealtimeNotifierThrows_DoesNotDeleteStoredPhysicalFile()
    {
        _realtimeNotifier.ExceptionToThrow = new InvalidOperationException("Fallo simulado de SignalR");
        var payload = "%PDF-1.7 persistido"u8.ToArray();
        using var stream = new MemoryStream(payload);
        var input = new AttachmentUploadInput(stream, "persistido.pdf", "application/pdf", payload.LongLength);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _sut.UploadAsync(_openTicket.Id, input, _requester.Id, UserRole.Solicitante));

        Assert.Equal(1, _fileStorage.SaveCallCount);
        Assert.Equal(1, _unitOfWork.SaveChangesCallCount);
        Assert.Single(_attachmentRepository.Attachments);
        Assert.Empty(_fileStorage.DeletedPaths);
        Assert.NotNull(_fileStorage.LastSavedPath);
        Assert.True(_fileStorage.StoredFiles.ContainsKey(_fileStorage.LastSavedPath!));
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
            Title = "Ticket adjuntos",
            Description = "Descripción",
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

    private TicketAttachment SeedAttachment(
        Guid ticketId,
        User uploader,
        string fileName,
        string contentType,
        byte[] bytes,
        int minutesOffset = 0)
    {
        var storagePath = $"{ticketId:N}/{Guid.NewGuid():N}{Path.GetExtension(fileName)}";
        _fileStorage.StoredFiles[storagePath] = bytes;

        var attachment = new TicketAttachment
        {
            Id = Guid.NewGuid(),
            TicketId = ticketId,
            UploadedById = uploader.Id,
            UploadedBy = uploader,
            FileName = fileName,
            ContentType = contentType,
            SizeBytes = bytes.LongLength,
            StoragePath = storagePath,
            UploadedAtUtc = _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(minutesOffset)
        };
        _attachmentRepository.Attachments.Add(attachment);
        return attachment;
    }

    private sealed class FakeTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _utcNow;

        public FakeTimeProvider(DateTimeOffset utcNow) => _utcNow = utcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int SaveChangesCallCount { get; private set; }
        public Exception? SaveChangesException { get; set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveChangesCallCount++;
            if (SaveChangesException is not null)
            {
                throw SaveChangesException;
            }

            return Task.FromResult(1);
        }

        public Task ExecuteInTransactionAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default) =>
            action(cancellationToken);

        public Task<TResult> ExecuteInTransactionAsync<TResult>(Func<CancellationToken, Task<TResult>> action, CancellationToken cancellationToken = default) =>
            action(cancellationToken);
    }

    private sealed class FakeFileStorageService : IFileStorageService
    {
        public Dictionary<string, byte[]> StoredFiles { get; } = new(StringComparer.Ordinal);
        public List<string> DeletedPaths { get; } = [];
        public int SaveCallCount { get; private set; }
        public int OpenReadCallCount { get; private set; }
        public string? LastSavedPath { get; private set; }
        public Exception? DeleteException { get; set; }

        public async Task<string> SaveAsync(
            Guid ticketId,
            string safeExtension,
            Stream content,
            CancellationToken cancellationToken = default)
        {
            SaveCallCount++;
            using var ms = new MemoryStream();
            await content.CopyToAsync(ms, cancellationToken);

            var path = $"{ticketId:N}/{Guid.NewGuid():N}{safeExtension}";
            StoredFiles[path] = ms.ToArray();
            LastSavedPath = path;
            return path;
        }

        public Task<Stream?> OpenReadAsync(string storagePath, CancellationToken cancellationToken = default)
        {
            OpenReadCallCount++;
            if (!StoredFiles.TryGetValue(storagePath, out var bytes))
            {
                return Task.FromResult<Stream?>(null);
            }

            return Task.FromResult<Stream?>(new MemoryStream(bytes, writable: false));
        }

        public Task DeleteIfExistsAsync(string storagePath, CancellationToken cancellationToken = default)
        {
            DeletedPaths.Add(storagePath);
            if (DeleteException is not null)
            {
                throw DeleteException;
            }

            StoredFiles.Remove(storagePath);
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add((logLevel, formatter(state, exception), exception));
        }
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

    private sealed class InMemoryTicketAttachmentRepository : ITicketAttachmentRepository
    {
        public List<TicketAttachment> Attachments { get; } = [];

        public Task<IReadOnlyList<TicketAttachment>> GetByTicketIdAsync(
            Guid ticketId,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<TicketAttachment> result = Attachments
                .Where(a => a.TicketId == ticketId)
                .OrderBy(a => a.UploadedAtUtc)
                .ThenBy(a => a.Id)
                .ToList();
            return Task.FromResult(result);
        }

        public Task<TicketAttachment?> GetByIdAndTicketIdAsync(
            Guid ticketId,
            Guid attachmentId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Attachments.FirstOrDefault(a => a.TicketId == ticketId && a.Id == attachmentId));

        public Task AddAsync(TicketAttachment attachment, CancellationToken cancellationToken = default)
        {
            Attachments.Add(attachment);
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
