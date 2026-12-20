using ResolveDesk.Application.DTOs.SlaPolicies;

namespace ResolveDesk.Application.Interfaces;

public interface ISlaPolicyService
{
    Task<IReadOnlyList<SlaPolicyDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<SlaPolicyDto> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<SlaPolicyDto> UpdateAsync(int id, UpdateSlaPolicyRequest request, CancellationToken cancellationToken = default);
    Task<SlaPolicyDto> UpdateStatusAsync(int id, UpdateSlaPolicyStatusRequest request, CancellationToken cancellationToken = default);
}
