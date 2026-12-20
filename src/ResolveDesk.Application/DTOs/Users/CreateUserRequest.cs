using System.ComponentModel.DataAnnotations;
using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Application.DTOs.Users;

public sealed record CreateUserRequest(
    [Required(ErrorMessage = "El nombre completo es obligatorio.")]
    [StringLength(150, MinimumLength = 2, ErrorMessage = "El nombre completo debe tener entre 2 y 150 caracteres.")]
    string FullName,

    [Required(ErrorMessage = "El correo electrónico es obligatorio.")]
    [EmailAddress(ErrorMessage = "El correo electrónico no tiene un formato válido.")]
    [MaxLength(200, ErrorMessage = "El correo electrónico no puede superar los 200 caracteres.")]
    string Email,

    [Required(ErrorMessage = "La contraseña es obligatoria.")]
    [MinLength(8, ErrorMessage = "La contraseña debe tener al menos 8 caracteres.")]
    [MaxLength(128, ErrorMessage = "La contraseña no puede superar los 128 caracteres.")]
    string Password,

    [EnumDataType(typeof(UserRole), ErrorMessage = "El rol especificado no es válido.")]
    UserRole Role);
