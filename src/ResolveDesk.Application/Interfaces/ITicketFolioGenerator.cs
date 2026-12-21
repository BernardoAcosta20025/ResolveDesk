namespace ResolveDesk.Application.Interfaces;

public interface ITicketFolioGenerator
{
    Task<string> GenerateNextFolioAsync(int year, CancellationToken cancellationToken = default);
}
