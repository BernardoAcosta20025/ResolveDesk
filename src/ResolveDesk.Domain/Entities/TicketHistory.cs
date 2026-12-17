namespace ResolveDesk.Domain.Entities;

public class TicketHistory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TicketId { get; set; }
    public Ticket Ticket { get; set; } = null!;

    public Guid ChangedById { get; set; }
    public User ChangedBy { get; set; } = null!;

    public string FieldName { get; set; } = string.Empty;
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public DateTime ChangedAtUtc { get; set; } = DateTime.UtcNow;
}
