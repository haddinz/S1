namespace Support.Auth.Id.Domain.ValueObject;

public sealed class ProxySettings
{
    public const string SectionName = "Proxy";

    public int ForwardLimit { get; init; } = 1;
    public string[] KnownProxies { get; init; } = [];
    public string[] KnownNetworks { get; init; } = [];
}
