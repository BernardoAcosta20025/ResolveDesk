using ResolveDesk.Application.DTOs.Realtime;
using ResolveDesk.Application.DTOs.Sla;

namespace ResolveDesk.WebAPI.Realtime;

public interface ITicketHubClient
{
    Task TicketCreated(TicketCreatedEvent notification);

    Task TicketUpdated(TicketUpdatedEvent notification);

    Task TicketAssigned(TicketAssignedEvent notification);

    Task TicketStatusChanged(TicketStatusChangedEvent notification);

    Task TicketCommentAdded(TicketCommentAddedEvent notification);

    Task TicketAttachmentUploaded(TicketAttachmentUploadedEvent notification);

    Task SlaAlertTriggered(SlaAlertNotification notification);
}
