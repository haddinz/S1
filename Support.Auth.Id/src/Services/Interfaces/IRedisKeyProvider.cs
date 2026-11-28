namespace Support.Auth.Id.Services.Interfaces;

public interface IRedisKeyProvider
{
    string Build(string domain, string entity, string id);
}
