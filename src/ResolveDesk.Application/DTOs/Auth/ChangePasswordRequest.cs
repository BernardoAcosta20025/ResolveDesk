using System.ComponentModel.DataAnnotations;

namespace ResolveDesk.Application.DTOs.Auth;

public sealed record ChangePasswordRequest(
    [Required(ErrorMessage = "La contraseña actual es obligatoria.")]
    string CurrentPassword,

    [Required(ErrorMessage = "La nueva contraseña es obligatoria.")]
    [StringLength(128, MinimumLength = 8, ErrorMessage = "La nueva contraseña debe tener entre 8 y 128 caracteres.")]
    string NewPassword);
