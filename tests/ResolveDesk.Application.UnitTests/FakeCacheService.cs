using System.Text.Json;
using ResolveDesk.Application.Interfaces;

namespace ResolveDesk.Application.UnitTests;

internal sealed class FakeCacheService : ICacheService
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly Dictionary<string, string> _store = new(StringComparer.Ordinal);

    public bool ThrowOnOperations { get; set; }
    public Exception? ExceptionToThrow { get; set; }
    public Action<IReadOnlyList<string>>? OnRemoveMany { get; set; }

    public int GetCallCount { get; private set; }
    public int SetCallCount { get; private set; }
    public int RemoveCallCount { get; private set; }

    public List<string> RequestedKeys { get; } = [];
    public List<string> WrittenKeys { get; } = [];
    public List<string> RemovedKeys { get; } = [];

    public bool ContainsKey(string key) => _store.ContainsKey(key);

    public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        GetCallCount++;
        RequestedKeys.Add(key);
        ThrowIfConfigured();

        if (!_store.TryGetValue(key, out var json))
        {
            return Task.FromResult<T?>(default);
        }

        var value = JsonSerializer.Deserialize<T>(json, SerializerOptions);
        return Task.FromResult(value);
    }

    public Task SetAsync<T>(
        string key,
        T value,
        TimeSpan? absoluteExpiration = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        SetCallCount++;
        WrittenKeys.Add(key);
        ThrowIfConfigured();

        _store[key] = JsonSerializer.Serialize(value, SerializerOptions);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        RemoveCallCount++;
        RemovedKeys.Add(key);
        ThrowIfConfigured();

        _store.Remove(key);
        return Task.CompletedTask;
    }

    public Task RemoveManyAsync(IEnumerable<string> keys, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var keyList = keys
            .Where(static k => !string.IsNullOrWhiteSpace(k))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        OnRemoveMany?.Invoke(keyList);
        RemoveCallCount += keyList.Length;
        RemovedKeys.AddRange(keyList);
        ThrowIfConfigured();

        foreach (var key in keyList)
        {
            _store.Remove(key);
        }

        return Task.CompletedTask;
    }

    private void ThrowIfConfigured()
    {
        if (ThrowOnOperations)
        {
            throw ExceptionToThrow ?? new InvalidOperationException("Simulated cache failure.");
        }
    }
}
