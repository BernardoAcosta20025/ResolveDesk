using System.ComponentModel.DataAnnotations;

namespace ResolveDesk.Application.DTOs.Auth;

public sealed record LoginRequest(
    [Required(ErrorMessage = "El correo electrónico es obligatorio.")]
    [EmailAddress(ErrorMessage = "El correo electrónico no tiene un formato válido.")]
    string Email,

    [Required(ErrorMessage = "La contraseña es obligatoria.")]
    string Password);
