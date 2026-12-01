using NetScope.Cli.Common;
using NetScope.Cli.Security;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Auth;

public sealed class LogoutCommand : AsyncCommand<AuthCommandSettings>
{
    private readonly ITokenStore _tokenStore;

    public LogoutCommand()
        : this(new CredentialCacheTokenStore())
    {
    }

    internal LogoutCommand(ITokenStore tokenStore)
    {
        _tokenStore = tokenStore;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        AuthCommandSettings settings,
        CancellationToken cancellationToken)
    {
        try
        {
            await _tokenStore.DeleteAsync(cancellationToken);
            Console.WriteLine("Signed out. Local session has been cleared.");
            return ExitCodes.Success;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return ExitCodes.Interrupted;
        }
        catch (Exception)
        {
            Console.Error.WriteLine("Secure token storage is unavailable. Unable to clear local session.");
            return ExitCodes.UnexpectedError;
        }
    }
}
