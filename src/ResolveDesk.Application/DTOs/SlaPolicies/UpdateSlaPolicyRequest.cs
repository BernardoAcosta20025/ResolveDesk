using System.ComponentModel.DataAnnotations;

namespace ResolveDesk.Application.DTOs.SlaPolicies;

public sealed record UpdateSlaPolicyRequest(
    [Range(1, int.MaxValue, ErrorMessage = "El tiempo de primera respuesta debe ser mayor a 0 minutos.")]
    int FirstResponseMinutes,

    [Range(1, int.MaxValue, ErrorMessage = "El tiempo de resolución debe ser mayor a 0 minutos.")]
    int ResolutionMinutes);
