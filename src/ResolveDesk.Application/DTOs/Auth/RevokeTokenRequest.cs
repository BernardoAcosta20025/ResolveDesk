using System.ComponentModel.DataAnnotations;

namespace ResolveDesk.Application.DTOs.Auth;

public sealed record RevokeTokenRequest(
    [Required(ErrorMessage = "El refresh token es obligatorio.")]
    string RefreshToken);
