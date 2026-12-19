using System.ComponentModel.DataAnnotations;

namespace ResolveDesk.Application.DTOs.Auth;

public sealed record RefreshTokenRequest(
    [Required(ErrorMessage = "El refresh token es obligatorio.")]
    string RefreshToken);
