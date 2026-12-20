using ResolveDesk.Application.DTOs.Categories;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Domain.Entities;
using ResolveDesk.Domain.Exceptions;

namespace ResolveDesk.Application.Services;

public sealed class CategoryService : ICategoryService
{
    private const int MaxNameLength = 100;
    private const int MaxDescriptionLength = 300;

    private readonly ICategoryRepository _categoryRepository;
    private readonly IUnitOfWork _unitOfWork;

    public CategoryService(
        ICategoryRepository categoryRepository,
        IUnitOfWork unitOfWork)
    {
        _categoryRepository = categoryRepository ?? throw new ArgumentNullException(nameof(categoryRepository));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<IReadOnlyList<CategoryDto>> GetAllAsync(
        bool includeInactive = false,
        CancellationToken cancellationToken = default)
    {
        var categories = await _categoryRepository.GetAllAsync(includeInactive, cancellationToken);
        return categories.Select(ToDto).ToList();
    }

    public async Task<CategoryDto> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var category = await _categoryRepository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException($"No se encontró la categoría con id {id}.");

        return ToDto(category);
    }

    public async Task<CategoryDto> CreateAsync(
        CreateCategoryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var (trimmedName, normalizedName, trimmedDescription) = NormalizeAndValidate(request.Name, request.Description);

        if (await _categoryRepository.ExistsByNormalizedNameAsync(normalizedName, excludeId: null, cancellationToken))
        {
            throw new ConflictException($"Ya existe una categoría con el nombre '{trimmedName}'.");
        }

        var category = new Category
        {
            Name = trimmedName,
            NormalizedName = normalizedName,
            Description = trimmedDescription,
            IsActive = true
        };

        await _categoryRepository.AddAsync(category, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return ToDto(category);
    }

    public async Task<CategoryDto> UpdateAsync(
        int id,
        UpdateCategoryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var (trimmedName, normalizedName, trimmedDescription) = NormalizeAndValidate(request.Name, request.Description);

        var category = await _categoryRepository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException($"No se encontró la categoría con id {id}.");

        if (await _categoryRepository.ExistsByNormalizedNameAsync(normalizedName, excludeId: id, cancellationToken))
        {
            throw new ConflictException($"Ya existe una categoría con el nombre '{trimmedName}'.");
        }

        category.Name = trimmedName;
        category.NormalizedName = normalizedName;
        category.Description = trimmedDescription;

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return ToDto(category);
    }

    public async Task<CategoryDto> UpdateStatusAsync(
        int id,
        UpdateCategoryStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var category = await _categoryRepository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException($"No se encontró la categoría con id {id}.");

        if (category.IsActive != request.IsActive)
        {
            category.IsActive = request.IsActive;
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return ToDto(category);
    }

    private static (string TrimmedName, string NormalizedName, string TrimmedDescription) NormalizeAndValidate(
        string? name,
        string? description)
    {
        var trimmedName = name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedName))
        {
            throw new BusinessRuleException("El nombre de la categoría es obligatorio.");
        }

        if (trimmedName.Length > MaxNameLength)
        {
            throw new BusinessRuleException($"El nombre de la categoría no puede superar los {MaxNameLength} caracteres.");
        }

        var trimmedDescription = description?.Trim() ?? string.Empty;
        if (trimmedDescription.Length > MaxDescriptionLength)
        {
            throw new BusinessRuleException($"La descripción no puede superar los {MaxDescriptionLength} caracteres.");
        }

        return (trimmedName, trimmedName.ToLowerInvariant(), trimmedDescription);
    }

    private static CategoryDto ToDto(Category category) =>
        new(category.Id, category.Name, category.Description, category.IsActive);
}
