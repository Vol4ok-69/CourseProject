using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Commits;

public sealed partial class CommitsCreateCommand : AsyncCommand<CommitsCreateCommandSettings>
{
    private static readonly string[] SupportedDateFormats =
    [
        "yyyy-MM-dd'T'HH:mm:ss'Z'",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'",
        "yyyy-MM-dd'T'HH:mm:sszzz",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz"
    ];

    private readonly CliApiClientFactory _clientFactory;

    public CommitsCreateCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal CommitsCreateCommand(CliApiClientFactory clientFactory)
    {
        _clientFactory = clientFactory;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        CommitsCreateCommandSettings settings,
        CancellationToken cancellationToken)
    {
        if (!SelectorPath.IsValid(settings.ProjectId))
        {
            Console.Error.WriteLine("Селектор проекта не должен быть пустым; если указано число, оно должно быть положительным.");
            return ExitCodes.InvalidArguments;
        }

        var commitUrl = settings.CommitUrl?.Trim() ?? string.Empty;
        if (!IsValidGitHubCommitUrl(commitUrl))
        {
            Console.Error.WriteLine("URL коммита должен быть корректным HTTPS-URL коммита GitHub (https://github.com/{owner}/{repository}/commit/{sha}).");
            return ExitCodes.InvalidArguments;
        }

        try
        {
            var clientResult = await _clientFactory.CreateAuthenticatedAsync(settings, cancellationToken: cancellationToken);

            if (!clientResult.IsSuccess)
            {
                if (clientResult.ExitCode == ExitCodes.AuthenticationFailed)
                {
                    Console.Error.WriteLine("Вы не вошли в систему. Сначала выполните 'netscope auth login <USERNAME>'.");
                }
                else
                {
                    Console.Error.WriteLine(clientResult.ErrorMessage);
                }

                return clientResult.ExitCode;
            }

            using var scope = clientResult.Scope!;
            var requestUri = new Uri(scope.BaseUri, $"api/projects/{SelectorPath.Encode(settings.ProjectId)}/commits").AbsoluteUri;
            var payload = new CreateCommitDto
            {
                CommitUrl = commitUrl
            };

            using var content = JsonContent.Create(payload);
            var response = await scope.ApiClient.SendAsync<CommitDto>(
                HttpMethod.Post,
                requestUri,
                content,
                cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Не удалось создать коммит.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.Created || response.Data is null)
            {
                Console.Error.WriteLine("Не удалось создать коммит: неожиданный ответ API.");
                return ExitCodes.ApiError;
            }

            CommitOutput.WriteCommit(scope.Configuration.Output.Format, response.Data);
            return ExitCodes.Success;
        }
        catch (HttpRequestException)
        {
            Console.Error.WriteLine("Не удалось подключиться к API. Проверьте URL API и сетевое подключение.");
            return ExitCodes.ApiError;
        }
        catch (JsonException)
        {
            Console.Error.WriteLine("API вернул недопустимый формат ответа.");
            return ExitCodes.ApiError;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return ExitCodes.Interrupted;
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("Истекло время ожидания запроса к API.");
            return ExitCodes.ApiError;
        }
        catch (Exception)
        {
            Console.Error.WriteLine("При выполнении команды произошла непредвиденная ошибка.");
            return ExitCodes.UnexpectedError;
        }
    }

    private static bool IsValidGitHubCommitUrl(string commitUrl)
    {
        if (string.IsNullOrWhiteSpace(commitUrl) ||
            !Uri.TryCreate(commitUrl, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase) ||
            !uri.IsDefaultPort ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment))
        {
            return false;
        }

        return GitHubCommitPathRegex().IsMatch(uri.AbsolutePath);
    }

    [GeneratedRegex("^/[A-Za-z0-9._-]+/[A-Za-z0-9._-]+/commit/[0-9a-fA-F]{7,64}/?$", RegexOptions.CultureInvariant)]
    private static partial Regex GitHubCommitPathRegex();
}
