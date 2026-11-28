using Microsoft.Extensions.Options;
using Support.Auth.Id.Domain.ValueObject;
using Support.Auth.Id.Services.Interfaces;

namespace Support.Auth.Id.Services;

public sealed class RedisKeyProvider : IRedisKeyProvider
{
    private readonly string _prefix;

    public RedisKeyProvider(IOptions<RedisSettings> options)
    {
        _prefix = options.Value.Prefix;
    }

    public string Build(string domain, string entity, string id)
    {
        ValidateSegment(domain, nameof(domain));
        ValidateSegment(entity, nameof(entity));
        ValidateSegment(id, nameof(id));

        return string.Join(':', _prefix, domain, entity, id);
    }

    private static void ValidateSegment(string segment, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(segment, parameterName);

        if (segment.Contains(':'))
        {
            throw new ArgumentException(
                "Redis key segments must not contain ':'.",
                parameterName
            );
        }
    }
}
