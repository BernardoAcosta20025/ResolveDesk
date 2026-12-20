using ResolveDesk.Application.DTOs.Users;
using ResolveDesk.Domain.Enums;

namespace ResolveDesk.Application.Interfaces;

public interface IUserAdminService
{
    Task<IReadOnlyList<UserAdminDto>> GetAllAsync(UserRole? role = null, bool? isActive = null, CancellationToken cancellationToken = default);
    Task<UserAdminDto> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<UserAdminDto> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken = default);
    Task<UserAdminDto> UpdateRoleAsync(Guid id, UpdateUserRoleRequest request, Guid actorUserId, CancellationToken cancellationToken = default);
    Task<UserAdminDto> UpdateStatusAsync(Guid id, UpdateUserStatusRequest request, Guid actorUserId, CancellationToken cancellationToken = default);
}
