using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Application.DTOs.Auth;

public sealed record UserProfileDto(
    Guid Id,
    string FullName,
    string Email,
    UserRole Role,
    bool IsActive,
    DateTime CreatedAtUtc);
