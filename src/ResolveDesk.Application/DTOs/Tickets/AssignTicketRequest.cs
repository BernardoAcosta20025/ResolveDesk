using System.ComponentModel.DataAnnotations;

namespace ResolveDesk.Application.DTOs.Tickets;

public sealed record AssignTicketRequest(
    [Required(ErrorMessage = "El identificador del agente es obligatorio.")]
    Guid AgentId,

    uint RowVersion);
