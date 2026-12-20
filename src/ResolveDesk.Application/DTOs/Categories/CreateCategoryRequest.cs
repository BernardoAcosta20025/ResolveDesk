using System.ComponentModel.DataAnnotations;

namespace ResolveDesk.Application.DTOs.Categories;

public sealed record CreateCategoryRequest(
    [Required(ErrorMessage = "El nombre de la categoría es obligatorio.")]
    [MaxLength(100, ErrorMessage = "El nombre de la categoría no puede superar los 100 caracteres.")]
    string Name,

    [MaxLength(300, ErrorMessage = "La descripción no puede superar los 300 caracteres.")]
    string? Description = null);
