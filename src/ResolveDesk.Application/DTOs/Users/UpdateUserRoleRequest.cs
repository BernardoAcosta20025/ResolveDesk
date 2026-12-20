using System.ComponentModel.DataAnnotations;
using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Application.DTOs.Users;

public sealed record UpdateUserRoleRequest(
    [EnumDataType(typeof(UserRole), ErrorMessage = "El rol especificado no es válido.")]
    UserRole Role);
