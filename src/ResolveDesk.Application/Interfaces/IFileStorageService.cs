namespace ResolveDesk.Application.Interfaces;

public interface IFileStorageService
{
    Task<string> SaveAsync(
        Guid ticketId,
        string safeExtension,
        Stream content,
        CancellationToken cancellationToken = default);

    Task<Stream?> OpenReadAsync(
        string storagePath,
        CancellationToken cancellationToken = default);

    Task DeleteIfExistsAsync(
        string storagePath,
        CancellationToken cancellationToken = default);
}
