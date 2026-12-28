namespace ResolveDesk.Application.DTOs.Dashboard;

public sealed record CategoryDistributionDto(
    int CategoryId,
    string CategoryName,
    int Count,
    double Percentage);
