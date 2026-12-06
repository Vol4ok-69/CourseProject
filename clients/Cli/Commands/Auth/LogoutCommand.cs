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
            Console.WriteLine("Выход выполнен. Локальный сеанс очищен.");
            return ExitCodes.Success;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return ExitCodes.Interrupted;
        }
        catch (Exception)
        {
            Console.Error.WriteLine("Защищённое хранилище токенов недоступно. Не удалось очистить локальный сеанс.");
            return ExitCodes.UnexpectedError;
        }
    }
}
