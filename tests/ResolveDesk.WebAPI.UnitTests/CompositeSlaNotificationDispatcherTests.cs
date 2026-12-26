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
}
