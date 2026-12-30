using System.IO.Pipelines;
using System.Security.Claims;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Connections.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ResolveDesk.Application.DTOs.Common;
using ResolveDesk.Application.DTOs.Realtime;
using ResolveDesk.Application.DTOs.Sla;
using ResolveDesk.Application.DTOs.Tickets;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Domain.Enums;
using ResolveDesk.WebAPI.Realtime;

namespace ResolveDesk.WebAPI.UnitTests;

internal sealed record DispatchedHubCall(string EventName, IReadOnlyList<string> Groups, object Payload);

internal sealed class RecordingLogger<T> : ILogger<T>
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

internal sealed class FakeGroupManager : IGroupManager
{
    public List<(string ConnectionId, string GroupName)> Added { get; } = [];
    public List<(string ConnectionId, string GroupName)> Removed { get; } = [];

    public Task AddToGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
    {
        Added.Add((connectionId, groupName));
        return Task.CompletedTask;
    }

    public Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
    {
        Removed.Add((connectionId, groupName));
        return Task.CompletedTask;
    }
}

internal sealed class FakeHubCallerContext : HubCallerContext
{
    private readonly string _connectionId;
    private readonly ClaimsPrincipal? _user;
    private readonly CancellationToken _connectionAborted;
    private readonly Dictionary<object, object?> _items = [];
    private readonly FeatureCollection _features = new();

    public FakeHubCallerContext(
        string connectionId,
        ClaimsPrincipal? user,
        CancellationToken connectionAborted = default)
    {
        _connectionId = connectionId;
        _user = user;
        _connectionAborted = connectionAborted;
    }

    public override string ConnectionId => _connectionId;
    public override string? UserIdentifier => _user?.FindFirstValue("sub");
    public override ClaimsPrincipal? User => _user;
    public override IDictionary<object, object?> Items => _items;
    public override IFeatureCollection Features => _features;
    public override CancellationToken ConnectionAborted => _connectionAborted;

    public override void Abort()
    {
    }
}

internal sealed class FakeConnectionUserFeature : IConnectionUserFeature
{
    public ClaimsPrincipal? User { get; set; }
}

internal sealed class FakeConnectionContext : ConnectionContext
{
    private readonly FeatureCollection _features = new();

    public FakeConnectionContext(ClaimsPrincipal? user)
    {
        _features.Set<IConnectionUserFeature>(new FakeConnectionUserFeature { User = user });
    }

    public override string ConnectionId { get; set; } = "conn-test-1";
    public override IFeatureCollection Features => _features;
    public override IDictionary<object, object?> Items { get; set; } = new Dictionary<object, object?>();
    public override IDuplexPipe Transport { get; set; } = null!;

    public static HubConnectionContext CreateHubConnectionContext(ClaimsPrincipal? user) =>
        new(new FakeConnectionContext(user), new HubConnectionContextOptions(), NullLoggerFactory.Instance);
}

internal sealed class FakeHubContext : IHubContext<TicketHub, ITicketHubClient>
{
    private readonly FakeHubClients _clients = new();

    public List<DispatchedHubCall> Calls => _clients.Calls;

    public Exception? ExceptionToThrow
    {
        get => _clients.ExceptionToThrow;
        set => _clients.ExceptionToThrow = value;
    }

    public IHubClients<ITicketHubClient> Clients => _clients;

    public IGroupManager Groups { get; } = new FakeGroupManager();

    private sealed class FakeHubClients : IHubClients<ITicketHubClient>
    {
        public List<DispatchedHubCall> Calls { get; } = [];
        public Exception? ExceptionToThrow { get; set; }

        public ITicketHubClient All => throw new NotSupportedException();
        public ITicketHubClient AllExcept(IReadOnlyList<string> excludedConnectionIds) => throw new NotSupportedException();
        public ITicketHubClient Client(string connectionId) => throw new NotSupportedException();
        public ITicketHubClient Clients(IReadOnlyList<string> connectionIds) => throw new NotSupportedException();
        public ITicketHubClient Group(string groupName) => new RecordingTicketHubClient([groupName], Calls, ExceptionToThrow);
        public ITicketHubClient GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => throw new NotSupportedException();
        public ITicketHubClient Groups(IReadOnlyList<string> groupNames) => new RecordingTicketHubClient(groupNames.ToArray(), Calls, ExceptionToThrow);
        public ITicketHubClient User(string userId) => throw new NotSupportedException();
        public ITicketHubClient Users(IReadOnlyList<string> userIds) => throw new NotSupportedException();
    }

    private sealed class RecordingTicketHubClient : ITicketHubClient
    {
        private readonly IReadOnlyList<string> _groups;
        private readonly List<DispatchedHubCall> _calls;
        private readonly Exception? _exceptionToThrow;

        public RecordingTicketHubClient(
            IReadOnlyList<string> groups,
            List<DispatchedHubCall> calls,
            Exception? exceptionToThrow)
        {
            _groups = groups;
            _calls = calls;
            _exceptionToThrow = exceptionToThrow;
        }

        public Task TicketCreated(TicketCreatedEvent notification) => Record(nameof(TicketCreated), notification);
        public Task TicketUpdated(TicketUpdatedEvent notification) => Record(nameof(TicketUpdated), notification);
        public Task TicketAssigned(TicketAssignedEvent notification) => Record(nameof(TicketAssigned), notification);
        public Task TicketStatusChanged(TicketStatusChangedEvent notification) => Record(nameof(TicketStatusChanged), notification);
        public Task TicketCommentAdded(TicketCommentAddedEvent notification) => Record(nameof(TicketCommentAdded), notification);
        public Task TicketAttachmentUploaded(TicketAttachmentUploadedEvent notification) => Record(nameof(TicketAttachmentUploaded), notification);
        public Task SlaAlertTriggered(SlaAlertNotification notification) => Record(nameof(SlaAlertTriggered), notification);

        private Task Record(string eventName, object payload)
        {
            if (_exceptionToThrow is not null)
            {
                return Task.FromException(_exceptionToThrow);
            }

            _calls.Add(new DispatchedHubCall(eventName, _groups, payload));
            return Task.CompletedTask;
        }
    }
}

internal sealed class FakeTicketService : ITicketService
{
    public Func<Guid, Guid, UserRole, CancellationToken, Task>? OnEnsureCanAccessTicketAsync { get; set; }
    public List<(Guid TicketId, Guid ActorUserId, UserRole ActorRole)> AccessChecks { get; } = [];

    public Task EnsureCanAccessTicketAsync(
        Guid ticketId,
        Guid actorUserId,
        UserRole actorRole,
        CancellationToken cancellationToken = default)
    {
        AccessChecks.Add((ticketId, actorUserId, actorRole));
        return OnEnsureCanAccessTicketAsync?.Invoke(ticketId, actorUserId, actorRole, cancellationToken)
            ?? Task.CompletedTask;
    }

    public Task<TicketDetailDto> CreateAsync(CreateTicketRequest request, Guid actorUserId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<PagedResult<TicketSummaryDto>> GetPagedAsync(TicketFilterQuery query, Guid actorUserId, UserRole actorRole, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<TicketDetailDto> GetByIdAsync(Guid ticketId, Guid actorUserId, UserRole actorRole, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<TicketDetailDto> GetByFolioAsync(string folio, Guid actorUserId, UserRole actorRole, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<TicketHistoryDto>> GetHistoryAsync(Guid ticketId, Guid actorUserId, UserRole actorRole, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<TicketDetailDto> UpdateAsync(Guid ticketId, UpdateTicketRequest request, Guid actorUserId, UserRole actorRole, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<TicketDetailDto> AssignAsync(Guid ticketId, AssignTicketRequest request, Guid actorUserId, UserRole actorRole, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<AssignableAgentDto>> GetAssignableAgentsAsync(CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<TicketDetailDto> ChangeStatusAsync(Guid ticketId, ChangeTicketStatusRequest request, Guid actorUserId, UserRole actorRole, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}
