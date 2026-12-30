using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Application.DTOs.Tickets;

public sealed record AssignableAgentDto(
    Guid Id,
    string FullName,
    string Email,
    UserRole Role);
