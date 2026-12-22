using ResolveDesk.Application.DTOs.Categories;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Application.Services;
using ResolveDesk.Domain.Entities;
using ResolveDesk.Domain.Exceptions;

namespace ResolveDesk.Application.UnitTests;

public sealed class CategoryServiceTests
{
    private readonly InMemoryCategoryRepository _categoryRepository = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly CategoryService _sut;

    public CategoryServiceTests()
    {
        _sut = new CategoryService(_categoryRepository, _unitOfWork);
    }

    [Fact]
    public async Task GetAllAsync_RespectsIncludeInactiveFlag()
    {
        SeedCategory("Soporte Técnico", "Hardware y red", isActive: true);
        SeedCategory("Legacy", "Categoría archivada", isActive: false);
        SeedCategory("Accesos", "Cuentas", isActive: true);

        var activeOnly = await _sut.GetAllAsync(includeInactive: false);
        var all = await _sut.GetAllAsync(includeInactive: true);

        Assert.Equal(2, activeOnly.Count);
        Assert.All(activeOnly, c => Assert.True(c.IsActive));
        Assert.Equal(["Accesos", "Soporte Técnico"], activeOnly.Select(c => c.Name).ToArray());

        Assert.Equal(3, all.Count);
        Assert.Contains(all, c => c.Name == "Legacy" && !c.IsActive);
    }

    [Fact]
    public async Task GetByIdAsync_WhenCategoryDoesNotExist_ThrowsNotFoundException()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.GetByIdAsync(999));
    }

    [Fact]
    public async Task CreateAsync_WithValidRequest_TrimsFieldsNormalizesAndPersists()
    {
        var request = new CreateCategoryRequest("  Infraestructura Cloud  ", "  Servidores y red  ");

        var result = await _sut.CreateAsync(request);

        Assert.True(result.Id > 0);
        Assert.Equal("Infraestructura Cloud", result.Name);
        Assert.Equal("Servidores y red", result.Description);
        Assert.True(result.IsActive);

        var persisted = Assert.Single(_categoryRepository.Categories);
        Assert.Equal("infraestructura cloud", persisted.NormalizedName);
        Assert.Equal(1, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task CreateAsync_WhenDuplicateNameCaseInsensitive_ThrowsConflictException()
    {
        SeedCategory("Soporte Técnico", "Descripción original", isActive: true);

        await Assert.ThrowsAsync<ConflictException>(
            () => _sut.CreateAsync(new CreateCategoryRequest("  soporte técnico ", "Duplicada")));

        Assert.Single(_categoryRepository.Categories);
        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task UpdateAsync_WithValidRequestAndSameEntityCasing_UpdatesSuccessfully()
    {
        var existing = SeedCategory("General", "Descripción previa", isActive: true);

        var updated = await _sut.UpdateAsync(
            existing.Id,
            new UpdateCategoryRequest("  GENERAL  ", "  Nueva descripción  "));

        Assert.Equal(existing.Id, updated.Id);
        Assert.Equal("GENERAL", updated.Name);
        Assert.Equal("Nueva descripción", updated.Description);
        Assert.Equal("general", existing.NormalizedName);
        Assert.Equal(1, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task UpdateAsync_WhenNameConflictsWithAnotherCategory_ThrowsConflictException()
    {
        var first = SeedCategory("Redes", "Red corporativa", isActive: true);
        SeedCategory("Accesos", "Cuentas", isActive: true);

        await Assert.ThrowsAsync<ConflictException>(
            () => _sut.UpdateAsync(first.Id, new UpdateCategoryRequest("  ACCESOS ", "Otra descripción")));

        Assert.Equal("Redes", first.Name);
        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task UpdateAsync_WhenCategoryDoesNotExist_ThrowsNotFoundException()
    {
        await Assert.ThrowsAsync<NotFoundException>(
            () => _sut.UpdateAsync(404, new UpdateCategoryRequest("Nueva", "Desc")));

        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task UpdateStatusAsync_ChangesIsActiveAndThrowsWhenNotFound()
    {
        var existing = SeedCategory("Facturación", "Pagos", isActive: true);

        var deactivated = await _sut.UpdateStatusAsync(existing.Id, new UpdateCategoryStatusRequest(false));
        Assert.False(deactivated.IsActive);
        Assert.False(existing.IsActive);
        Assert.Equal(1, _unitOfWork.SaveChangesCallCount);

        var reactivated = await _sut.UpdateStatusAsync(existing.Id, new UpdateCategoryStatusRequest(true));
        Assert.True(reactivated.IsActive);
        Assert.True(existing.IsActive);
        Assert.Equal(2, _unitOfWork.SaveChangesCallCount);

        await Assert.ThrowsAsync<NotFoundException>(
            () => _sut.UpdateStatusAsync(999, new UpdateCategoryStatusRequest(false)));
    }

    private Category SeedCategory(string name, string description, bool isActive)
    {
        var trimmed = name.Trim();
        var category = new Category
        {
            Id = _categoryRepository.NextId(),
            Name = trimmed,
            NormalizedName = trimmed.ToLowerInvariant(),
            Description = description,
            IsActive = isActive
        };

        _categoryRepository.Categories.Add(category);
        return category;
    }

    private sealed class InMemoryCategoryRepository : ICategoryRepository
    {
        private int _sequence;
        public List<Category> Categories { get; } = new();

        public int NextId() => ++_sequence;

        public Task<IReadOnlyList<Category>> GetAllAsync(
            bool includeInactive = false,
            CancellationToken cancellationToken = default)
        {
            IEnumerable<Category> query = Categories;
            if (!includeInactive)
            {
                query = query.Where(c => c.IsActive);
            }

            IReadOnlyList<Category> result = query.OrderBy(c => c.Name).ToList();
            return Task.FromResult(result);
        }

        public Task<Category?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Categories.FirstOrDefault(c => c.Id == id));

        public Task<bool> ExistsByNormalizedNameAsync(
            string normalizedName,
            int? excludeId = null,
            CancellationToken cancellationToken = default)
        {
            var exists = Categories.Any(c =>
                c.NormalizedName == normalizedName &&
                (!excludeId.HasValue || c.Id != excludeId.Value));

            return Task.FromResult(exists);
        }

        public Task AddAsync(Category category, CancellationToken cancellationToken = default)
        {
            if (category.Id == 0)
            {
                category.Id = NextId();
            }

            Categories.Add(category);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int SaveChangesCallCount { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveChangesCallCount++;
            return Task.FromResult(1);
        }

        public Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> action,
            CancellationToken cancellationToken = default) =>
            action(cancellationToken);

        public Task<TResult> ExecuteInTransactionAsync<TResult>(
            Func<CancellationToken, Task<TResult>> action,
            CancellationToken cancellationToken = default) =>
            action(cancellationToken);
    }
}
