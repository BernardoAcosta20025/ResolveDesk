using ResolveDesk.Application.DTOs.SlaPolicies;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Domain.Entities;
using ResolveDesk.Domain.Exceptions;

namespace ResolveDesk.Application.Services;

public sealed class SlaPolicyService : ISlaPolicyService
{
    private readonly ISlaPolicyRepository _slaPolicyRepository;
    private readonly IUnitOfWork _unitOfWork;

    public SlaPolicyService(
        ISlaPolicyRepository slaPolicyRepository,
        IUnitOfWork unitOfWork)
    {
        _slaPolicyRepository = slaPolicyRepository ?? throw new ArgumentNullException(nameof(slaPolicyRepository));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<IReadOnlyList<SlaPolicyDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var policies = await _slaPolicyRepository.GetAllOrderedByPriorityAsync(cancellationToken);
        return policies.Select(ToDto).ToList();
    }

    public async Task<SlaPolicyDto> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var policy = await _slaPolicyRepository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException($"No se encontró la política de SLA con id {id}.");

        return ToDto(policy);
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
