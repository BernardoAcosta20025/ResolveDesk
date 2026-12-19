namespace ResolveDesk.Application.DTOs.Auth;

public sealed record RegisterRequest(string FullName, string Email, string Password);
