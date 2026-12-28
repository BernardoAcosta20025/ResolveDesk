using System.Text;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MsOptions = Microsoft.Extensions.Options.Options;
using ResolveDesk.Application;
using ResolveDesk.Application.Caching;
using ResolveDesk.Application.DTOs.Categories;
using ResolveDesk.Application.Interfaces;
using ResolveDesk.Application.Services;
using ResolveDesk.Infrastructure;
using ResolveDesk.Infrastructure.Caching;
using AppRedisCacheOptions = ResolveDesk.Application.Options.RedisCacheOptions;

namespace ResolveDesk.WebAPI.UnitTests;

public sealed class RedisCacheServiceTests
{
    [Fact]
    public async Task SetAndGetAsync_RoundTripsCatalogListUsingDefaultTtl()
    {
        var distributedCache = new FakeDistributedCache();
        var logger = new RecordingLogger<RedisCacheService>();
        var options = MsOptions.Create(new AppRedisCacheOptions { DefaultCatalogTtlMinutes = 25 });
        var sut = new RedisCacheService(distributedCache, options, logger);

        IReadOnlyList<CategoryDto> expected =
        [
            new CategoryDto(1, "Soporte Técnico", "Hardware y red", true),
            new CategoryDto(2, "Accesos", "Cuentas", true)
        ];

        await sut.SetAsync(CacheKeys.CategoriesActive, expected);
        var loaded = await sut.GetAsync<IReadOnlyList<CategoryDto>>(CacheKeys.CategoriesActive);

        Assert.NotNull(loaded);
        Assert.Equal(2, loaded.Count);
        Assert.Equal("Soporte Técnico", loaded[0].Name);
        Assert.Equal(TimeSpan.FromMinutes(25), distributedCache.LastOptions?.AbsoluteExpirationRelativeToNow);
        Assert.Empty(logger.Entries);
    }

    [Fact]
    public async Task Operations_WhenDistributedCacheThrows_FailOpenAndLogWarning()
    {
        var distributedCache = new FakeDistributedCache
        {
            ExceptionToThrow = new InvalidOperationException("Redis connection refused.")
        };
        var logger = new RecordingLogger<RedisCacheService>();
        var sut = new RedisCacheService(distributedCache, MsOptions.Create(new AppRedisCacheOptions()), logger);

        var value = await sut.GetAsync<CategoryDto>(CacheKeys.CategoryById(1));
        await sut.SetAsync(CacheKeys.CategoryById(1), new CategoryDto(1, "Soporte", "Desc", true));
        await sut.RemoveAsync(CacheKeys.CategoryById(1));
        await sut.RemoveManyAsync([CacheKeys.CategoriesActive, CacheKeys.CategoriesAll]);

        Assert.Null(value);
        Assert.Equal(4, logger.Entries.Count);
        Assert.All(logger.Entries, entry =>
        {
            Assert.Equal(LogLevel.Warning, entry.Level);
            Assert.IsType<InvalidOperationException>(entry.Exception);
        });
    }

    [Fact]
    public async Task GetAsync_WhenStoredPayloadIsInvalidJson_FailsOpenAndLogsWarning()
    {
        var distributedCache = new FakeDistributedCache();
        distributedCache.SeedRaw(CacheKeys.CategoryById(7), Encoding.UTF8.GetBytes("{invalid-json"));
        var logger = new RecordingLogger<RedisCacheService>();
        var sut = new RedisCacheService(distributedCache, MsOptions.Create(new AppRedisCacheOptions()), logger);

        var value = await sut.GetAsync<CategoryDto>(CacheKeys.CategoryById(7));

        Assert.Null(value);
        var warning = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, warning.Level);
    }

    [Fact]
    public async Task Operations_WhenCanceled_PropagateOperationCanceledException()
    {
        var distributedCache = new FakeDistributedCache
        {
            ExceptionToThrow = new OperationCanceledException()
        };
        var logger = new RecordingLogger<RedisCacheService>();
        var sut = new RedisCacheService(distributedCache, MsOptions.Create(new AppRedisCacheOptions()), logger);

        await Assert.ThrowsAsync<OperationCanceledException>(() => sut.GetAsync<CategoryDto>(CacheKeys.CategoryById(1)));
        await Assert.ThrowsAsync<OperationCanceledException>(() => sut.SetAsync(CacheKeys.CategoryById(1), new CategoryDto(1, "A", "B", true)));
        await Assert.ThrowsAsync<OperationCanceledException>(() => sut.RemoveAsync(CacheKeys.CategoryById(1)));
        await Assert.ThrowsAsync<OperationCanceledException>(() => sut.RemoveManyAsync([CacheKeys.CategoriesActive]));
        Assert.Empty(logger.Entries);
    }

    [Fact]
    public void AddInfrastructure_WhenRedisDisabledOrMissingConnectionString_KeepsNullCacheService()
    {
        var configDisabled = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=resolvedesk;Username=u;Password=p",
                ["ConnectionStrings:Redis"] = "localhost:6379",
                ["RedisCache:Enabled"] = "false"
            })
            .Build();

        var servicesDisabled = new ServiceCollection();
        servicesDisabled.AddLogging();
        servicesDisabled.AddApplication();
        servicesDisabled.AddInfrastructure(configDisabled);
        using var providerDisabled = servicesDisabled.BuildServiceProvider();

        Assert.IsType<NullCacheService>(providerDisabled.GetRequiredService<ICacheService>());

        var configMissingConn = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=resolvedesk;Username=u;Password=p",
                ["RedisCache:Enabled"] = "true"
            })
            .Build();

        var servicesMissingConn = new ServiceCollection();
        servicesMissingConn.AddLogging();
        servicesMissingConn.AddApplication();
        servicesMissingConn.AddInfrastructure(configMissingConn);
        using var providerMissingConn = servicesMissingConn.BuildServiceProvider();

        Assert.IsType<NullCacheService>(providerMissingConn.GetRequiredService<ICacheService>());
    }

    [Fact]
    public void AddInfrastructure_WhenRedisEnabledWithConnectionString_RegistersRedisCacheService()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=resolvedesk;Username=u;Password=p",
                ["ConnectionStrings:Redis"] = "localhost:6379",
                ["RedisCache:Enabled"] = "true",
                ["RedisCache:InstanceName"] = "resolvedesk:",
                ["RedisCache:DefaultCatalogTtlMinutes"] = "20",
                ["RedisCache:ConnectTimeoutMs"] = "2000",
                ["RedisCache:SyncTimeoutMs"] = "2000"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplication();
        services.AddInfrastructure(config);
        using var provider = services.BuildServiceProvider();

        Assert.IsType<RedisCacheService>(provider.GetRequiredService<ICacheService>());
    }

    private sealed class FakeDistributedCache : IDistributedCache
    {
        private readonly Dictionary<string, byte[]> _entries = new(StringComparer.Ordinal);

        public Exception? ExceptionToThrow { get; set; }
        public DistributedCacheEntryOptions? LastOptions { get; private set; }

        public void SeedRaw(string key, byte[] payload) => _entries[key] = payload;

        public byte[]? Get(string key) => throw new NotSupportedException();

        public Task<byte[]?> GetAsync(string key, CancellationToken token = default)
        {
            ThrowIfConfigured();
            return Task.FromResult(_entries.TryGetValue(key, out var bytes) ? bytes : null);
        }

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options) =>
            throw new NotSupportedException();

        public Task SetAsync(
            string key,
            byte[] value,
            DistributedCacheEntryOptions options,
            CancellationToken token = default)
        {
            ThrowIfConfigured();
            LastOptions = options;
            _entries[key] = value;
            return Task.CompletedTask;
        }

        public void Refresh(string key) => throw new NotSupportedException();

        public Task RefreshAsync(string key, CancellationToken token = default) => Task.CompletedTask;

        public void Remove(string key) => throw new NotSupportedException();

        public Task RemoveAsync(string key, CancellationToken token = default)
        {
            ThrowIfConfigured();
            _entries.Remove(key);
            return Task.CompletedTask;
        }

        private void ThrowIfConfigured()
        {
            if (ExceptionToThrow is not null)
            {
                throw ExceptionToThrow;
            }
        }
    }
}
