using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Domain.Entities;

public class SlaPolicy
{
    public int Id { get; set; }
    public TicketPriority Priority { get; set; }
    public int FirstResponseMinutes { get; set; }
    public int ResolutionMinutes { get; set; }
    public bool IsActive { get; set; } = true;
}
