using System.ComponentModel.DataAnnotations;

namespace ResolveDesk.Application.DTOs.Tickets;

public sealed record CreateTicketCommentRequest(
    [Required(ErrorMessage = "El contenido del comentario es obligatorio.")]
    [MaxLength(3000, ErrorMessage = "El comentario no puede superar los 3000 caracteres.")]
    string Body,

    bool IsInternalNote = false);
