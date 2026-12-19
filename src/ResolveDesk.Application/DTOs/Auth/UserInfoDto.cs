namespace ResolveDesk.Application.DTOs.Auth;

public sealed record UserInfoDto(Guid Id, string FullName, string Email, string Role);
