using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using ResolveDesk.Application.DTOs.Sla;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Domain.Enums;
using ResolveDesk.Infrastructure.Sla;
using ResolveDesk.WebAPI.Realtime;

namespace ResolveDesk.WebAPI.UnitTests;

public sealed class CompositeSlaNotificationDispatcherTests
{
    [Fact]
    public async Task DispatchAsync_ExecutesLoggingAndSignalRAndSendsExclusivelyToStaffGroups()
    {
        var loggingLogger = new RecordingLogger<LoggingSlaNotificationDispatcher>();
        var loggingDispatcher = new LoggingSlaNotificationDispatcher(loggingLogger);
        var hubContext = new FakeHubContext();
        var signalRDispatcher = new SignalRSlaNotificationDispatcher(hubContext);
        var compositeLogger = new RecordingLogger<CompositeSlaNotificationDispatcher>();

        var sut = new CompositeSlaNotificationDispatcher(loggingDispatcher, signalRDispatcher, compositeLogger);
        var notification = CreateSampleNotification(assignedAgentId: Guid.NewGuid());

        await sut.DispatchAsync(notification);

        var logEntry = Assert.Single(loggingLogger.Entries);
        Assert.Equal(LogLevel.Warning, logEntry.Level);

        var hubCall = Assert.Single(hubContext.Calls);
        Assert.Equal(nameof(ITicketHubClient.SlaAlertTriggered), hubCall.EventName);
        Assert.Equal(notification, hubCall.Payload);
        Assert.Equal(
            [
                TicketHubGroups.RoleStaff,
                TicketHubGroups.TicketStaff(notification.TicketId),
                TicketHubGroups.User(notification.AssignedAgentId!.Value)
            ],
            hubCall.Groups);
        Assert.DoesNotContain(TicketHubGroups.Ticket(notification.TicketId), hubCall.Groups);
        Assert.DoesNotContain(TicketHubGroups.User(notification.RequesterId), hubCall.Groups);
        Assert.Empty(compositeLogger.Entries);
    }

    [Fact]
    public async Task DispatchAsync_WithoutAssignedAgent_SendsOnlyToRoleStaffAndTicketStaff()
    {
        var hubContext = new FakeHubContext();
        var signalRDispatcher = new SignalRSlaNotificationDispatcher(hubContext);
        var notification = CreateSampleNotification(assignedAgentId: null);

        await signalRDispatcher.DispatchAsync(notification);

        var hubCall = Assert.Single(hubContext.Calls);
        Assert.Equal(
            [TicketHubGroups.RoleStaff, TicketHubGroups.TicketStaff(notification.TicketId)],
            hubCall.Groups);
        Assert.DoesNotContain(TicketHubGroups.Ticket(notification.TicketId), hubCall.Groups);
        Assert.DoesNotContain(TicketHubGroups.User(notification.RequesterId), hubCall.Groups);
    }

    [Fact]
    public async Task DispatchAsync_WhenSignalRFails_PreservesStructuredLoggingAndLogsErrorWithoutRethrowing()
    {
        var loggingLogger = new RecordingLogger<LoggingSlaNotificationDispatcher>();
        var loggingDispatcher = new LoggingSlaNotificationDispatcher(loggingLogger);
        var hubContext = new FakeHubContext
        {
            ExceptionToThrow = new InvalidOperationException("Error SignalR en alerta SLA")
        };
        var signalRDispatcher = new SignalRSlaNotificationDispatcher(hubContext);
        var compositeLogger = new RecordingLogger<CompositeSlaNotificationDispatcher>();

        var sut = new CompositeSlaNotificationDispatcher(loggingDispatcher, signalRDispatcher, compositeLogger);
        var notification = CreateSampleNotification(assignedAgentId: Guid.NewGuid());

        var exception = await Record.ExceptionAsync(() => sut.DispatchAsync(notification));

        Assert.Null(exception);
        Assert.Single(loggingLogger.Entries);
        var errorLog = Assert.Single(compositeLogger.Entries);
        Assert.Equal(LogLevel.Error, errorLog.Level);
        Assert.IsType<InvalidOperationException>(errorLog.Exception);
    }

    [Fact]
    public async Task DispatchAsync_WhenFirstDispatcherFails_StillExecutesSecondDispatcherAndLogsError()
    {
        var executionOrder = new List<string>();
        var failingFirst = new DelegateSlaNotificationDispatcher((_, _) =>
        {
            executionOrder.Add("first");
            throw new InvalidOperationException("Fallo en primer dispatcher");
        });
        var succeedingSecond = new DelegateSlaNotificationDispatcher((_, _) =>
        {
            executionOrder.Add("second");
            return Task.CompletedTask;
        });
        var compositeLogger = new RecordingLogger<CompositeSlaNotificationDispatcher>();

        var sut = new CompositeSlaNotificationDispatcher([failingFirst, succeedingSecond], compositeLogger);
        var notification = CreateSampleNotification(assignedAgentId: null);

        var exception = await Record.ExceptionAsync(() => sut.DispatchAsync(notification));

        Assert.Null(exception);
        Assert.Equal(["first", "second"], executionOrder);
        var errorLog = Assert.Single(compositeLogger.Entries);
        Assert.Equal(LogLevel.Error, errorLog.Level);
        Assert.IsType<InvalidOperationException>(errorLog.Exception);
    }

    [Fact]
    public async Task ServiceProvider_WithValidateScopesAndValidateOnBuild_ResolvesCompositeWithoutCircularDependencyAndExecutesInOrder()
    {
        var executionOrder = new List<string>();
        var loggingLogger = new CallbackLogger<LoggingSlaNotificationDispatcher>(() => executionOrder.Add("logging"));
        var compositeLogger = new RecordingLogger<CompositeSlaNotificationDispatcher>();
        var innerHubContext = new FakeHubContext();
        var trackingHubContext = new OrderTrackingHubContext(innerHubContext, () => executionOrder.Add("signalr"));

        var services = new ServiceCollection();
        services.AddSingleton<ILogger<LoggingSlaNotificationDispatcher>>(loggingLogger);
        services.AddSingleton<ILogger<CompositeSlaNotificationDispatcher>>(compositeLogger);
        services.AddSingleton<IHubContext<TicketHub, ITicketHubClient>>(trackingHubContext);
        services.AddSingleton<ISlaNotificationDispatcher, LoggingSlaNotificationDispatcher>();

        services.TryAddSingleton<LoggingSlaNotificationDispatcher>();
        services.TryAddSingleton<SignalRSlaNotificationDispatcher>();
        services.Replace(ServiceDescriptor.Singleton<ISlaNotificationDispatcher>(sp =>
            new CompositeSlaNotificationDispatcher(
                new ISlaNotificationDispatcher[]
                {
                    sp.GetRequiredService<LoggingSlaNotificationDispatcher>(),
                    sp.GetRequiredService<SignalRSlaNotificationDispatcher>()
                },
                sp.GetRequiredService<ILogger<CompositeSlaNotificationDispatcher>>())));

        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

        var dispatcher = provider.GetRequiredService<ISlaNotificationDispatcher>();
        Assert.IsType<CompositeSlaNotificationDispatcher>(dispatcher);

        var notification = CreateSampleNotification(assignedAgentId: Guid.NewGuid());
        await dispatcher.DispatchAsync(notification);

        Assert.Equal(["logging", "signalr"], executionOrder);
        Assert.Single(loggingLogger.Entries);
        var hubCall = Assert.Single(innerHubContext.Calls);
        Assert.Equal(nameof(ITicketHubClient.SlaAlertTriggered), hubCall.EventName);
        Assert.Empty(compositeLogger.Entries);
    }

    private static SlaAlertNotification CreateSampleNotification(Guid? assignedAgentId) =>
        new(
            Guid.NewGuid(),
            "TCK-2026-0099",
            "Caída de servidor",
            assignedAgentId,
            Guid.NewGuid(),
            TicketPriority.Critica,
            DateTime.UtcNow.AddMinutes(15),
            SlaAlertType.Warning80Percent,
            85.5,
            DateTime.UtcNow);

    private sealed class DelegateSlaNotificationDispatcher : ISlaNotificationDispatcher
    {
        private readonly Func<SlaAlertNotification, CancellationToken, Task> _handler;

        public DelegateSlaNotificationDispatcher(Func<SlaAlertNotification, CancellationToken, Task> handler)
        {
            _handler = handler;
        }

        public Task DispatchAsync(SlaAlertNotification notification, CancellationToken cancellationToken = default) =>
            _handler(notification, cancellationToken);
    }

    private sealed class CallbackLogger<T> : ILogger<T>
    {
        private readonly Action _onLog;

        public CallbackLogger(Action onLog)
        {
            _onLog = onLog;
        }

        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            _onLog();
            Entries.Add((logLevel, formatter(state, exception)));
        }
    }

    private sealed class OrderTrackingHubContext : IHubContext<TicketHub, ITicketHubClient>
    {
        private readonly FakeHubContext _inner;
        private readonly Action _onDispatch;

        public OrderTrackingHubContext(FakeHubContext inner, Action onDispatch)
        {
            _inner = inner;
            _onDispatch = onDispatch;
        }

        public IHubClients<ITicketHubClient> Clients => new OrderTrackingHubClients(_inner.Clients, _onDispatch);

        public IGroupManager Groups => _inner.Groups;

        private sealed class OrderTrackingHubClients : IHubClients<ITicketHubClient>
        {
            private readonly IHubClients<ITicketHubClient> _inner;
            private readonly Action _onDispatch;

            public OrderTrackingHubClients(IHubClients<ITicketHubClient> inner, Action onDispatch)
            {
                _inner = inner;
                _onDispatch = onDispatch;
            }

            public ITicketHubClient All => _inner.All;
            public ITicketHubClient AllExcept(IReadOnlyList<string> excludedConnectionIds) => _inner.AllExcept(excludedConnectionIds);
            public ITicketHubClient Client(string connectionId) => _inner.Client(connectionId);
            public ITicketHubClient Clients(IReadOnlyList<string> connectionIds) => _inner.Clients(connectionIds);
            public ITicketHubClient Group(string groupName) => _inner.Group(groupName);
            public ITicketHubClient GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => _inner.GroupExcept(groupName, excludedConnectionIds);
            public ITicketHubClient User(string userId) => _inner.User(userId);
            public ITicketHubClient Users(IReadOnlyList<string> userIds) => _inner.Users(userIds);

            public ITicketHubClient Groups(IReadOnlyList<string> groupNames)
            {
                _onDispatch();
                return _inner.Groups(groupNames);
            }
        }
    }
}
