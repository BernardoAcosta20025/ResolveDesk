using ResolveDesk.Application.Caching;
using ResolveDesk.Application.DTOs.SlaPolicies;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Domain.Entities;
using ResolveDesk.Domain.Exceptions;

namespace ResolveDesk.Application.Services;

public sealed class SlaPolicyService : ISlaPolicyService
{
    private readonly ISlaPolicyRepository _slaPolicyRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICacheService _cacheService;

    public SlaPolicyService(
        ISlaPolicyRepository slaPolicyRepository,
        IUnitOfWork unitOfWork,
        ICacheService? cacheService = null)
    {
        _slaPolicyRepository = slaPolicyRepository ?? throw new ArgumentNullException(nameof(slaPolicyRepository));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _cacheService = cacheService ?? NullCacheService.Instance;
    }

    public async Task<IReadOnlyList<SlaPolicyDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var cached = await _cacheService.GetAsync<IReadOnlyList<SlaPolicyDto>>(
            CacheKeys.SlaPoliciesAll,
            cancellationToken);
        if (cached is not null)
        {
            return cached;
        }

        var policies = await _slaPolicyRepository.GetAllOrderedByPriorityAsync(cancellationToken);
        IReadOnlyList<SlaPolicyDto> result = policies.Select(ToDto).ToList();

        await _cacheService.SetAsync(CacheKeys.SlaPoliciesAll, result, cancellationToken: cancellationToken);
        return result;
    }

    public async Task<SlaPolicyDto> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var cacheKey = CacheKeys.SlaPolicyById(id);
        var cached = await _cacheService.GetAsync<SlaPolicyDto>(cacheKey, cancellationToken);
        if (cached is not null)
        {
            return cached;
        }

        var policy = await _slaPolicyRepository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException($"No se encontró la política de SLA con id {id}.");

        var dto = ToDto(policy);
        await _cacheService.SetAsync(cacheKey, dto, cancellationToken: cancellationToken);
        return dto;
    }

    public async Task<SlaPolicyDto> UpdateAsync(
        int id,
        UpdateSlaPolicyRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.FirstResponseMinutes <= 0)
        {
            throw new BusinessRuleException("El tiempo de primera respuesta debe ser mayor a 0 minutos.");
        }

        if (request.ResolutionMinutes <= 0)
        {
            throw new BusinessRuleException("El tiempo de resolución debe ser mayor a 0 minutos.");
        }

        if (request.ResolutionMinutes < request.FirstResponseMinutes)
        {
            throw new BusinessRuleException("El tiempo de resolución debe ser mayor o igual al tiempo de primera respuesta.");
        }

        var policy = await _slaPolicyRepository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException($"No se encontró la política de SLA con id {id}.");

        policy.FirstResponseMinutes = request.FirstResponseMinutes;
        policy.ResolutionMinutes = request.ResolutionMinutes;

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await _cacheService.RemoveManyAsync(
            [CacheKeys.SlaPoliciesAll, CacheKeys.SlaPolicyById(id)],
            cancellationToken);

        return ToDto(policy);
    }

    public async Task<SlaPolicyDto> UpdateStatusAsync(
        int id,
        UpdateSlaPolicyStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var policy = await _slaPolicyRepository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException($"No se encontró la política de SLA con id {id}.");

        if (policy.IsActive != request.IsActive)
        {
            policy.IsActive = request.IsActive;
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            await _cacheService.RemoveManyAsync(
                [CacheKeys.SlaPoliciesAll, CacheKeys.SlaPolicyById(id)],
                cancellationToken);
        }

        return ToDto(policy);
    }

    private static SlaPolicyDto ToDto(SlaPolicy policy) =>
        new(
            policy.Id,
            policy.Priority.ToString(),
            policy.FirstResponseMinutes,
            policy.ResolutionMinutes,
            policy.IsActive);
}
