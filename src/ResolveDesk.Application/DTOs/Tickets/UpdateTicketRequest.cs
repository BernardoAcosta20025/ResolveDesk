using System.ComponentModel.DataAnnotations;
using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Application.DTOs.Tickets;

public sealed record UpdateTicketRequest(
    [Required(ErrorMessage = "El título del ticket es obligatorio.")]
    [MaxLength(200, ErrorMessage = "El título del ticket no puede superar los 200 caracteres.")]
    string Title,

    [Required(ErrorMessage = "La descripción del ticket es obligatoria.")]
    [MaxLength(4000, ErrorMessage = "La descripción del ticket no puede superar los 4000 caracteres.")]
    string Description,

    [Range(1, int.MaxValue, ErrorMessage = "La categoría debe ser un identificador válido mayor que cero.")]
    int CategoryId,

    [EnumDataType(typeof(TicketPriority), ErrorMessage = "La prioridad especificada no es válida.")]
    TicketPriority Priority,

    uint RowVersion);
