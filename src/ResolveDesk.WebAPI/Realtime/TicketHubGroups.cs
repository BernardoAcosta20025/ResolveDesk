namespace ResolveDesk.WebAPI.Realtime;

public static class TicketHubGroups
{
    public const string RoleStaff = "role:staff";
    public const string RoleAdmin = "role:admin";

    public static string User(Guid userId) => $"user:{userId:D}";

    public static string Ticket(Guid ticketId) => $"ticket:{ticketId:D}";

    public static string TicketStaff(Guid ticketId) => $"ticket:{ticketId:D}:staff";
}
