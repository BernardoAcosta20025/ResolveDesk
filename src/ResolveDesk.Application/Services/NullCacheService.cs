using ResolveDesk.Application.Interfaces;

namespace ResolveDesk.Application.Services;

public sealed class NullCacheService : ICacheService
{
    public static NullCacheService Instance { get; } = new();

    public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default) =>
        Task.FromResult<T?>(default);

    public Task SetAsync<T>(
        string key,
        T value,
        TimeSpan? absoluteExpiration = null,
        CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task RemoveAsync(string key, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task RemoveManyAsync(IEnumerable<string> keys, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}
