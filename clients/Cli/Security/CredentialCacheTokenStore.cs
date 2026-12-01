using ktsu.CredentialCache;
using ktsu.CredentialCache.Storage;
using ktsu.Semantics.Strings;

using NativeCredentialCache = ktsu.CredentialCache.CredentialCache;

namespace NetScope.Cli.Security;

public sealed class CredentialCacheTokenStore : ITokenStore
{
    private const string ServiceName = "NetScope";

    private static readonly PersonaGUID Persona = SemanticString<PersonaGUID>.Create("9f1e7a42-6d3b-4c85-a920-1b7e5f3d8a61");

    private static readonly Lazy<NativeCredentialCache> Cache =
        new(() => new NativeCredentialCache(CredentialStoreFactory.CreateDefault(ServiceName)));

    public Task<string?> GetAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!Cache.Value.TryGet(Persona, out var credential))
        {
            return Task.FromResult<string?>(null);
        }

        if (credential is not CredentialWithToken tokenCredential)
        {
            throw new InvalidOperationException("Stored NetScope credential has an unexpected type.");
        }

        var token = tokenCredential.Token.ToString();

        return Task.FromResult<string?>(string.IsNullOrWhiteSpace(token) ? null : token);
    }

    public Task SetAsync(string token, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        cancellationToken.ThrowIfCancellationRequested();

        Cache.Value.AddOrReplace(Persona, new CredentialWithToken { Token = SemanticString<CredentialToken>.Create(token) });

        return Task.CompletedTask;
    }

    public Task DeleteAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        Cache.Value.Remove(Persona);

        return Task.CompletedTask;
    }
}
