using StackExchange.Redis;
using Support.Auth.Id.Services.Interfaces;

namespace Support.Auth.Id.Services;

public sealed class RedisConnectionService : IRedisConnectionService
{
    private readonly IConnectionMultiplexer _multiplexer;

    public RedisConnectionService(IConnectionMultiplexer multiplexer)
    {
        _multiplexer = multiplexer;
    }

    public bool IsConnected => _multiplexer.IsConnected;

    public Task<TimeSpan> PingAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return _multiplexer.GetDatabase().PingAsync();
    }
}
