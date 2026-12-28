using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ResolveDesk.Application.Interfaces;
using AppRedisCacheOptions = ResolveDesk.Application.Options.RedisCacheOptions;

namespace ResolveDesk.Infrastructure.Caching;

public sealed class RedisCacheService : ICacheService
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IDistributedCache _distributedCache;
    private readonly AppRedisCacheOptions _options;
    private readonly ILogger<RedisCacheService> _logger;

    public RedisCacheService(
        IDistributedCache distributedCache,
        IOptions<AppRedisCacheOptions> options,
        ILogger<RedisCacheService> logger)
    {
        _distributedCache = distributedCache ?? throw new ArgumentNullException(nameof(distributedCache));
        _options = (options ?? throw new ArgumentNullException(nameof(options))).Value;
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return default;
        }

        try
        {
            var payload = await _distributedCache.GetAsync(key, cancellationToken);
            if (payload is null || payload.Length == 0)
            {
                return default;
            }

            return JsonSerializer.Deserialize<T>(payload, SerializerOptions);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Fallo al leer la clave de caché '{CacheKey}' en Redis. Se degradará a la base de datos.",
                key);
            return default;
        }
    }

    public async Task SetAsync<T>(
        string key,
        T value,
        TimeSpan? absoluteExpiration = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        try
        {
            var ttl = absoluteExpiration ?? TimeSpan.FromMinutes(Math.Max(1, _options.DefaultCatalogTtlMinutes));
            var entryOptions = new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = ttl
            };

            var payload = JsonSerializer.SerializeToUtf8Bytes(value, SerializerOptions);
            await _distributedCache.SetAsync(key, payload, entryOptions, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Fallo al escribir la clave de caché '{CacheKey}' en Redis. Se continuará sin caché.",
                key);
        }
    }

    public async Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        try
        {
            await _distributedCache.RemoveAsync(key, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Fallo al invalidar la clave de caché '{CacheKey}' en Redis. Se continuará sin interrumpir la operación.",
                key);
        }
    }

    public async Task RemoveManyAsync(IEnumerable<string> keys, CancellationToken cancellationToken = default)
    {
        if (keys is null)
        {
            return;
        }

        var distinctKeys = keys
            .Where(static key => !string.IsNullOrWhiteSpace(key))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (distinctKeys.Length == 0)
        {
            return;
        }

        try
        {
            foreach (var key in distinctKeys)
            {
                await _distributedCache.RemoveAsync(key, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Fallo al invalidar claves de caché ({CacheKeyCount}) en Redis: {CacheKeys}. Se continuará sin interrumpir la operación.",
                distinctKeys.Length,
                string.Join(", ", distinctKeys));
        }
    }
}
