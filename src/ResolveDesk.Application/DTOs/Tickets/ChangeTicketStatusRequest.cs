using System.ComponentModel.DataAnnotations;
using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Application.DTOs.Tickets;

public sealed record ChangeTicketStatusRequest(
    [EnumDataType(typeof(TicketStatus), ErrorMessage = "El estado destino especificado no es válido.")]
    TicketStatus TargetStatus,

    uint RowVersion);
