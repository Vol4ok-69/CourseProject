using System.ComponentModel;
using System.Net;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Analyses;

public sealed class AnalysesCompareCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<PROJECT_SELECTOR>")]
    [Description("Селектор проекта (ID, имя или URL репозитория GitHub).")]
    public string ProjectSelector { get; init; } = string.Empty;

    [CommandOption("--base <ANALYSIS_ID>")]
    [Description("Идентификатор базового анализа.")]
    public int? BaseAnalysisId { get; init; }

    [CommandOption("--target <ANALYSIS_ID>")]
    [Description("Идентификатор целевого анализа. Без --base сравнивается с предыдущим завершённым анализом проекта.")]
    public int? TargetAnalysisId { get; init; }

    [CommandOption("--base-commit <COMMIT_SELECTOR>")]
    [Description("Селектор базового коммита.")]
    public string? BaseCommit { get; init; }

    [CommandOption("--target-commit <COMMIT_SELECTOR>")]
    [Description("Селектор целевого коммита.")]
    public string? TargetCommit { get; init; }

    [CommandOption("--show-unchanged")]
    [Description("Показывать таблицу оставшихся (неизменившихся) замечаний в табличном режиме.")]
    public bool ShowUnchanged { get; init; }
}

public sealed class AnalysesCompareCommand : AsyncCommand<AnalysesCompareCommandSettings>
{
    private readonly CliApiClientFactory _clientFactory;

    public AnalysesCompareCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal AnalysesCompareCommand(CliApiClientFactory clientFactory)
    {
        _clientFactory = clientFactory;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        AnalysesCompareCommandSettings settings,
        CancellationToken cancellationToken)
    {
        if (!SelectorPath.IsValid(settings.ProjectSelector))
        {
            Console.Error.WriteLine("Селектор проекта не должен быть пустым; если указано число, оно должно быть положительным.");
            return ExitCodes.InvalidArguments;
        }

        var hasAnalysisParams = settings.BaseAnalysisId.HasValue || settings.TargetAnalysisId.HasValue;
        var hasAnyCommitParam = settings.BaseCommit is not null || settings.TargetCommit is not null;

        if (hasAnalysisParams && hasAnyCommitParam)
        {
            Console.Error.WriteLine("Нельзя смешивать параметры анализов (--base/--target) и коммитов (--base-commit/--target-commit).");
            return ExitCodes.InvalidArguments;
        }

        if (!hasAnalysisParams && !hasAnyCommitParam)
        {
            Console.Error.WriteLine("Укажите пару анализов (--base и --target), только --target для сравнения с предыдущим, либо пару коммитов (--base-commit и --target-commit).");
            return ExitCodes.InvalidArguments;
        }

        var queryParts = new List<string>(2);

        if (hasAnyCommitParam)
        {
            if (string.IsNullOrWhiteSpace(settings.BaseCommit) || string.IsNullOrWhiteSpace(settings.TargetCommit))
            {
                Console.Error.WriteLine("Для сравнения коммитов необходимо указать оба параметра: --base-commit и --target-commit.");
                return ExitCodes.InvalidArguments;
            }

            queryParts.Add($"baseCommit={Uri.EscapeDataString(settings.BaseCommit.Trim())}");
            queryParts.Add($"targetCommit={Uri.EscapeDataString(settings.TargetCommit.Trim())}");
        }
        else
        {
            if (settings.BaseAnalysisId.HasValue && !settings.TargetAnalysisId.HasValue)
            {
                Console.Error.WriteLine("Параметр --base нельзя использовать без --target.");
                return ExitCodes.InvalidArguments;
            }

            if (settings.BaseAnalysisId.HasValue && settings.BaseAnalysisId.Value <= 0)
            {
                Console.Error.WriteLine("ID базового анализа (--base) должен быть положительным целым числом.");
                return ExitCodes.InvalidArguments;
            }

            if (settings.TargetAnalysisId.HasValue && settings.TargetAnalysisId.Value <= 0)
            {
                Console.Error.WriteLine("ID целевого анализа (--target) должен быть положительным целым числом.");
                return ExitCodes.InvalidArguments;
            }

            if (settings.BaseAnalysisId.HasValue && settings.TargetAnalysisId.HasValue &&
                settings.BaseAnalysisId.Value == settings.TargetAnalysisId.Value)
            {
                Console.Error.WriteLine("Нельзя сравнивать анализ сам с собой (--base == --target).");
                return ExitCodes.InvalidArguments;
            }

            if (settings.BaseAnalysisId.HasValue)
            {
                queryParts.Add($"baseAnalysisId={settings.BaseAnalysisId.Value}");
            }

            if (settings.TargetAnalysisId.HasValue)
            {
                queryParts.Add($"targetAnalysisId={settings.TargetAnalysisId.Value}");
            }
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
            var relativePath = $"api/projects/{SelectorPath.Encode(settings.ProjectSelector)}/analyses/compare?{string.Join("&", queryParts)}";
            var requestUri = new Uri(scope.BaseUri, relativePath).AbsoluteUri;

            var response = await scope.ApiClient.SendAsync<AnalysisComparisonDto>(
                HttpMethod.Get,
                requestUri,
                cancellationToken: cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Не удалось выполнить сравнение анализов.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.OK || response.Data is null)
            {
                Console.Error.WriteLine("Не удалось выполнить сравнение анализов: неожиданный ответ API.");
                return ExitCodes.ApiError;
            }

            AnalysisOutput.WriteComparison(scope.Configuration.Output.Format, response.Data, settings.ShowUnchanged);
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
    }
}
