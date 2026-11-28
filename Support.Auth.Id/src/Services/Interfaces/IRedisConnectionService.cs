namespace Support.Auth.Id.Services.Interfaces;

public interface IRedisConnectionService
{
    bool IsConnected { get; }

    Task<TimeSpan> PingAsync(CancellationToken cancellationToken = default);
}
