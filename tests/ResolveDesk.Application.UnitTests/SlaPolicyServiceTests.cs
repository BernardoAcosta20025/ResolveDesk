using ResolveDesk.Application.Caching;
using ResolveDesk.Application.DTOs.SlaPolicies;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Application.Services;
using ResolveDesk.Domain.Entities;
using ResolveDesk.Domain.Enums;
using ResolveDesk.Domain.Exceptions;

namespace ResolveDesk.Application.UnitTests;

public sealed class SlaPolicyServiceTests
{
    private readonly InMemorySlaPolicyRepository _slaPolicyRepository = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeCacheService _cacheService = new();
    private readonly SlaPolicyService _sut;

    public SlaPolicyServiceTests()
    {
        _sut = new SlaPolicyService(_slaPolicyRepository, _unitOfWork, _cacheService);
    }

    [Fact]
    public async Task GetAllAsync_ReturnsPoliciesOrderedByPriority()
    {
        SeedPolicy(4, TicketPriority.Critica, 15, 120);
        SeedPolicy(1, TicketPriority.Baja, 240, 2880);
        SeedPolicy(3, TicketPriority.Alta, 30, 480);
        SeedPolicy(2, TicketPriority.Media, 120, 1440);

        var result = await _sut.GetAllAsync();

        Assert.Equal(
            [TicketPriority.Baja.ToString(), TicketPriority.Media.ToString(), TicketPriority.Alta.ToString(), TicketPriority.Critica.ToString()],
            result.Select(p => p.Priority).ToArray());
    }

    [Fact]
    public async Task GetByIdAsync_WhenPolicyDoesNotExist_ThrowsNotFoundException()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.GetByIdAsync(99));
    }

    [Fact]
    public async Task UpdateAsync_WithValidTimes_UpdatesAndPersists()
    {
        var policy = SeedPolicy(1, TicketPriority.Alta, 30, 480);

        var updated = await _sut.UpdateAsync(policy.Id, new UpdateSlaPolicyRequest(60, 240));

        Assert.Equal(policy.Id, updated.Id);
        Assert.Equal(TicketPriority.Alta.ToString(), updated.Priority);
        Assert.Equal(60, updated.FirstResponseMinutes);
        Assert.Equal(240, updated.ResolutionMinutes);
        Assert.Equal(1, _unitOfWork.SaveChangesCallCount);
    }

    [Theory]
    [InlineData(0, 120)]
    [InlineData(-10, 120)]
    [InlineData(30, 0)]
    [InlineData(30, -5)]
    [InlineData(120, 60)]
    public async Task UpdateAsync_WithInvalidTimes_ThrowsBusinessRuleException(
        int firstResponseMinutes,
        int resolutionMinutes)
    {
        var policy = SeedPolicy(1, TicketPriority.Media, 120, 1440);

        await Assert.ThrowsAsync<BusinessRuleException>(
            () => _sut.UpdateAsync(policy.Id, new UpdateSlaPolicyRequest(firstResponseMinutes, resolutionMinutes)));

        Assert.Equal(120, policy.FirstResponseMinutes);
        Assert.Equal(1440, policy.ResolutionMinutes);
        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task UpdateAsync_WhenPolicyDoesNotExist_ThrowsNotFoundException()
    {
        await Assert.ThrowsAsync<NotFoundException>(
            () => _sut.UpdateAsync(404, new UpdateSlaPolicyRequest(30, 120)));

        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
    }

    [Fact]
    public async Task UpdateStatusAsync_ChangesIsActiveAndThrowsWhenNotFound()
    {
        var policy = SeedPolicy(2, TicketPriority.Baja, 240, 2880, isActive: true);

        var deactivated = await _sut.UpdateStatusAsync(policy.Id, new UpdateSlaPolicyStatusRequest(false));
        Assert.False(deactivated.IsActive);
        Assert.False(policy.IsActive);
        Assert.Equal(1, _unitOfWork.SaveChangesCallCount);

        var reactivated = await _sut.UpdateStatusAsync(policy.Id, new UpdateSlaPolicyStatusRequest(true));
        Assert.True(reactivated.IsActive);
        Assert.True(policy.IsActive);
        Assert.Equal(2, _unitOfWork.SaveChangesCallCount);

        await Assert.ThrowsAsync<NotFoundException>(
            () => _sut.UpdateStatusAsync(999, new UpdateSlaPolicyStatusRequest(false)));
    }

    [Fact]
    public async Task GetAllAsync_PopulatesCacheAndSecondReadHitsCache()
    {
        SeedPolicy(1, TicketPriority.Baja, 240, 2880);
        SeedPolicy(2, TicketPriority.Media, 120, 1440);

        var first = await _sut.GetAllAsync();
        var second = await _sut.GetAllAsync();

        Assert.Equal(2, first.Count);
        Assert.Equal(2, second.Count);
        Assert.Equal(1, _slaPolicyRepository.GetAllCallCount);
        Assert.True(_cacheService.ContainsKey(CacheKeys.SlaPoliciesAll));
    }

    [Fact]
    public async Task GetByIdAsync_PopulatesCacheAndSecondReadHitsCache()
    {
        var policy = SeedPolicy(3, TicketPriority.Alta, 30, 480);

        var first = await _sut.GetByIdAsync(policy.Id);
        var second = await _sut.GetByIdAsync(policy.Id);

        Assert.Equal(policy.Id, first.Id);
        Assert.Equal(TicketPriority.Alta.ToString(), second.Priority);
        Assert.Equal(1, _slaPolicyRepository.GetByIdCallCount);
        Assert.True(_cacheService.ContainsKey(CacheKeys.SlaPolicyById(policy.Id)));
    }

    [Fact]
    public async Task GetByIdAsync_WhenNotFound_DoesNotPopulateCache()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.GetByIdAsync(999));

        Assert.Equal(0, _cacheService.SetCallCount);
        Assert.False(_cacheService.ContainsKey(CacheKeys.SlaPolicyById(999)));
    }

    [Fact]
    public async Task UpdateAsync_InvalidatesListAndTargetEntityAfterCommit()
    {
        var target = SeedPolicy(1, TicketPriority.Alta, 30, 480);
        var other = SeedPolicy(2, TicketPriority.Critica, 15, 120);
        await _sut.GetAllAsync();
        await _sut.GetByIdAsync(target.Id);
        await _sut.GetByIdAsync(other.Id);

        int? saveCountAtInvalidation = null;
        _cacheService.OnRemoveMany = _ => saveCountAtInvalidation = _unitOfWork.SaveChangesCallCount;

        await _sut.UpdateAsync(target.Id, new UpdateSlaPolicyRequest(45, 360));

        Assert.Equal(1, saveCountAtInvalidation);
        Assert.False(_cacheService.ContainsKey(CacheKeys.SlaPoliciesAll));
        Assert.False(_cacheService.ContainsKey(CacheKeys.SlaPolicyById(target.Id)));
        Assert.True(_cacheService.ContainsKey(CacheKeys.SlaPolicyById(other.Id)));
    }

    [Fact]
    public async Task UpdateStatusAsync_InvalidatesOnlyWhenStatusActuallyChanges()
    {
        var policy = SeedPolicy(1, TicketPriority.Baja, 240, 2880, isActive: true);
        await _sut.GetAllAsync();
        await _sut.GetByIdAsync(policy.Id);

        // No-op: mismo estado IsActive = true
        await _sut.UpdateStatusAsync(policy.Id, new UpdateSlaPolicyStatusRequest(true));

        Assert.Equal(0, _unitOfWork.SaveChangesCallCount);
        Assert.Equal(0, _cacheService.RemoveCallCount);
        Assert.True(_cacheService.ContainsKey(CacheKeys.SlaPoliciesAll));
        Assert.True(_cacheService.ContainsKey(CacheKeys.SlaPolicyById(policy.Id)));

        // Cambio real: IsActive = false
        int? saveCountAtInvalidation = null;
        _cacheService.OnRemoveMany = _ => saveCountAtInvalidation = _unitOfWork.SaveChangesCallCount;

        await _sut.UpdateStatusAsync(policy.Id, new UpdateSlaPolicyStatusRequest(false));

        Assert.Equal(1, saveCountAtInvalidation);
        Assert.False(_cacheService.ContainsKey(CacheKeys.SlaPoliciesAll));
        Assert.False(_cacheService.ContainsKey(CacheKeys.SlaPolicyById(policy.Id)));
    }

    private SlaPolicy SeedPolicy(
        int id,
        TicketPriority priority,
        int firstResponseMinutes,
        int resolutionMinutes,
        bool isActive = true)
    {
        var policy = new SlaPolicy
        {
            Id = id,
            Priority = priority,
            FirstResponseMinutes = firstResponseMinutes,
            ResolutionMinutes = resolutionMinutes,
            IsActive = isActive
        };

        _slaPolicyRepository.Policies.Add(policy);
        return policy;
    }

    private sealed class InMemorySlaPolicyRepository : ISlaPolicyRepository
    {
        public List<SlaPolicy> Policies { get; } = new();
        public int GetAllCallCount { get; private set; }
        public int GetByIdCallCount { get; private set; }

        public Task<IReadOnlyList<SlaPolicy>> GetAllOrderedByPriorityAsync(
            CancellationToken cancellationToken = default)
        {
            GetAllCallCount++;
            IReadOnlyList<SlaPolicy> result = Policies.OrderBy(p => p.Priority).ToList();
            return Task.FromResult(result);
        }

        public Task<SlaPolicy?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            GetByIdCallCount++;
            return Task.FromResult(Policies.FirstOrDefault(p => p.Id == id));
        }

        public Task<SlaPolicy?> GetActiveByPriorityAsync(
            TicketPriority priority,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Policies.FirstOrDefault(p => p.Priority == priority && p.IsActive));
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
