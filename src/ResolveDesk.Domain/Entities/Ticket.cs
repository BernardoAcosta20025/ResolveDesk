using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Domain.Entities;

public class Ticket
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Folio { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public TicketStatus Status { get; set; } = TicketStatus.Nuevo;
    public TicketPriority Priority { get; set; } = TicketPriority.Media;

    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;

    public Guid RequesterId { get; set; }
    public User Requester { get; set; } = null!;

    public Guid? AssignedAgentId { get; set; }
    public User? AssignedAgent { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? FirstResponseAtUtc { get; set; }
    public DateTime? ResolvedAtUtc { get; set; }
    public DateTime? ClosedAtUtc { get; set; }

    // Control de SLA y pausas
    public DateTime? SlaDueAtUtc { get; set; }
    public DateTime? SlaPausedAtUtc { get; set; }
    public long SlaAccumulatedPausedSeconds { get; set; }
    public DateTime? SlaWarningSentAtUtc { get; set; }
    public DateTime? SlaBreachedAtUtc { get; set; }
    public bool IsSlaBreached { get; set; }

    // Token de concurrencia optimista (mapeado a xmin en PostgreSQL)
    public uint RowVersion { get; set; }

    public ICollection<TicketComment> Comments { get; set; } = new List<TicketComment>();
    public ICollection<TicketAttachment> Attachments { get; set; } = new List<TicketAttachment>();
    public ICollection<TicketHistory> History { get; set; } = new List<TicketHistory>();
}
