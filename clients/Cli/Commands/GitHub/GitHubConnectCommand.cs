using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using NetScope.Cli.Security;
using Spectre.Console;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.GitHub;

public sealed class GitHubConnectCommand : AsyncCommand<GitHubCommandSettings>
{
    private readonly CliApiClientFactory _clientFactory;
    private readonly IAnsiConsole? _console;

    public GitHubConnectCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal GitHubConnectCommand(CliApiClientFactory clientFactory, IAnsiConsole? console = null)
    {
        _clientFactory = clientFactory;
        _console = console;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        GitHubCommandSettings settings,
        CancellationToken cancellationToken)
    {
        try
        {
            var clientResult = await _clientFactory.CreateAuthenticatedAsync(settings, cancellationToken: cancellationToken);

            if (!clientResult.IsSuccess)
            {
                if (clientResult.ExitCode == ExitCodes.AuthenticationFailed)
                {
                    Console.Error.WriteLine("Not signed in. Run 'netscope auth login <USERNAME>' first.");
                }
                else
                {
                    Console.Error.WriteLine(clientResult.ErrorMessage);
                }

                return clientResult.ExitCode;
            }

            using var scope = clientResult.Scope!;

            var guideConsole = _console ?? (scope.Configuration.Output.Format == "json"
                ? AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(Console.Error) })
                : AnsiConsole.Console);

            PrintPatGuide(guideConsole);

            var secretResult = SecretInput.ReadSecret("GitHub Personal Access Token (PAT):", guideConsole);

            if (!secretResult.IsSuccess)
            {
                Console.Error.WriteLine(secretResult.ErrorMessage);
                return ExitCodes.InvalidArguments;
            }

            var requestUri = new Uri(scope.BaseUri, "api/auth/me/github").AbsoluteUri;
            var payload = new GitHubTokenRequestDto
            {
                Token = secretResult.Value!.Trim()
            };

            using var content = JsonContent.Create(payload);
            var response = await scope.ApiClient.SendAsync<GitHubIntegrationStatusDto>(
                HttpMethod.Put,
                requestUri,
                content,
                cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Failed to connect GitHub integration.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.OK || response.Data is null)
            {
                Console.Error.WriteLine("Failed to connect GitHub integration: unexpected API response.");
                return ExitCodes.ApiError;
            }

            GitHubStatusPrinter.Write(scope.Configuration.Output.Format, response.Data);
            return ExitCodes.Success;
        }
        catch (HttpRequestException)
        {
            Console.Error.WriteLine("Unable to connect to the API. Check the API URL and network connection.");
            return ExitCodes.ApiError;
        }
        catch (JsonException)
        {
            Console.Error.WriteLine("API returned an invalid response format.");
            return ExitCodes.ApiError;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return ExitCodes.Interrupted;
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("API request timed out.");
            return ExitCodes.ApiError;
        }
        catch (Exception)
        {
            Console.Error.WriteLine("An unexpected error occurred while executing the command.");
            return ExitCodes.UnexpectedError;
        }
    }

    private static void PrintPatGuide(IAnsiConsole console)
    {
        console.WriteLine("Создание GitHub Fine-grained Personal Access Token (PAT):");
        console.WriteLine("  1. Откройте: https://github.com/settings/personal-access-tokens/new");
        console.WriteLine("  2. Token name: NetScope CLI");
        console.WriteLine("  3. Expiration: выберите ограниченный срок действия согласно политике организации.");
        console.WriteLine("  4. Resource owner: выберите владельца репозиториев (личный аккаунт или организацию).");
        console.WriteLine("  5. Repository access: выберите 'Only select repositories' и отметьте только нужные репозитории.");
        console.WriteLine("  6. Repository permissions:");
        console.WriteLine("     - Contents: Read-only (чтение кода, истории коммитов и скачивание архивов)");
        console.WriteLine("     - Metadata: Read-only (включается автоматически, чтение метаданных)");
        console.WriteLine("  Важно: права Contents: Read and write, Administration, Workflows, Issues, Pull requests не требуются.");
        console.WriteLine("  NetScope не изменяет содержимое репозиториев. Для организаций может потребоваться одобрение токена владельцем.");
        console.WriteLine();
    }
}
