using System.ComponentModel.DataAnnotations;

namespace ResolveDesk.Application.DTOs.Auth;

public sealed record LoginRequest(
    [property: Required(ErrorMessage = "El correo electrónico es obligatorio.")]
    [property: EmailAddress(ErrorMessage = "El correo electrónico no tiene un formato válido.")]
    string Email,

    [property: Required(ErrorMessage = "La contraseña es obligatoria.")]
    string Password);
