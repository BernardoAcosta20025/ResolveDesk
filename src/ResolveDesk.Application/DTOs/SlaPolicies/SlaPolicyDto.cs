namespace ResolveDesk.Application.DTOs.SlaPolicies;

public sealed record SlaPolicyDto(
    int Id,
    string Priority,
    int FirstResponseMinutes,
    int ResolutionMinutes,
    bool IsActive);
