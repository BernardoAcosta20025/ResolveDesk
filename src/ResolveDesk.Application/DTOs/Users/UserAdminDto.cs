namespace ResolveDesk.Application.DTOs.Users;

public sealed record UserAdminDto(
    Guid Id,
    string FullName,
    string Email,
    string Role,
    bool IsActive,
    DateTime CreatedAtUtc);
