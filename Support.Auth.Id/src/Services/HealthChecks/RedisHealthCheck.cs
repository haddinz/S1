using Microsoft.Extensions.Diagnostics.HealthChecks;
using Support.Auth.Id.Services.Interfaces;

namespace Support.Auth.Id.Services.HealthChecks;

public sealed class RedisHealthCheck : IHealthCheck
{
    private readonly IRedisConnectionService _redis;

    public RedisHealthCheck(IRedisConnectionService redis)
    {
        _redis = redis;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default
    )
    {
        if (!_redis.IsConnected)
        {
            return HealthCheckResult.Unhealthy("Redis is disconnected.");
        }

        try
        {
            TimeSpan latency = await _redis.PingAsync(cancellationToken);

            return HealthCheckResult.Healthy(
                description: $"Redis latency: {latency.TotalMilliseconds:F2} ms.",
                data: new Dictionary<string, object>
                {
                    ["latencyMs"] = latency.TotalMilliseconds,
                }
            );
        }
        catch (Exception exception)
        {
            return HealthCheckResult.Unhealthy("Redis ping failed.", exception);
        }
    }
}
