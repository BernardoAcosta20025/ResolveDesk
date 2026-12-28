namespace ResolveDesk.Application.Options;

public sealed class RedisCacheOptions
{
    public const string SectionName = "RedisCache";

    public bool Enabled { get; set; } = true;
    public string InstanceName { get; set; } = "resolvedesk:";
    public int DefaultCatalogTtlMinutes { get; set; } = 20;
    public int ConnectTimeoutMs { get; set; } = 2000;
    public int SyncTimeoutMs { get; set; } = 2000;
}
