namespace Support.Auth.Id.Domain.ValueObject;

public sealed class RedisSettings
{
    public const string SectionName = "Redis";

    public string ConnectionString { get; init; } = string.Empty;
    public string Prefix { get; init; } = "auth:v1";
    public bool AbortConnect { get; init; } = false;
    public int ConnectTimeoutMs { get; init; } = 5000;
    public int SyncTimeoutMs { get; init; } = 5000;
    public int ConnectRetry { get; init; } = 3;
}