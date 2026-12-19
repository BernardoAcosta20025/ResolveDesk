using System.ComponentModel.DataAnnotations;

namespace ResolveDesk.Application.DTOs.Auth;

public sealed record RegisterRequest(
    [property: Required(ErrorMessage = "El nombre completo es obligatorio.")]
    [property: StringLength(150, MinimumLength = 2, ErrorMessage = "El nombre completo debe tener entre 2 y 150 caracteres.")]
    string FullName,

    [property: Required(ErrorMessage = "El correo electrónico es obligatorio.")]
    [property: EmailAddress(ErrorMessage = "El correo electrónico no tiene un formato válido.")]
    [property: MaxLength(200, ErrorMessage = "El correo electrónico no puede superar los 200 caracteres.")]
    string Email,

    [property: Required(ErrorMessage = "La contraseña es obligatoria.")]
    [property: MinLength(8, ErrorMessage = "La contraseña debe tener al menos 8 caracteres.")]
    [property: MaxLength(128, ErrorMessage = "La contraseña no puede superar los 128 caracteres.")]
    string Password);
