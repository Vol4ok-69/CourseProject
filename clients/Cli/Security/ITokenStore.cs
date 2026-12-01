namespace NetScope.Cli.Security;

public interface ITokenStore
{
    Task<string?> GetAsync(CancellationToken cancellationToken = default);

    Task SetAsync(string token, CancellationToken cancellationToken = default);

    Task DeleteAsync(CancellationToken cancellationToken = default);
}
