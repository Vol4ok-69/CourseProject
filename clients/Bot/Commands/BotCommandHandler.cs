using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using NetScope.Bot.Api;
using NetScope.Bot.Api.Contracts;

namespace NetScope.Bot.Commands;

/// <summary>
/// Обработчик пользовательских команд NetScope Telegram Bot.
/// </summary>
public sealed partial class BotCommandHandler
{
    private const int DefaultProjectsPageSize = 20;
    private const int DefaultAnalysesPageSize = 10;
    private const int MaxDisplayedFindings = 5;

    [GeneratedRegex("^[0-9a-fA-F]{7,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex CommitHashRegex();

    private readonly INetScopeBackendClient _backendClient;
    private readonly ILogger<BotCommandHandler> _logger;

    public BotCommandHandler(
        INetScopeBackendClient backendClient,
        ILogger<BotCommandHandler> logger)
    {
        _backendClient = backendClient ?? throw new ArgumentNullException(nameof(backendClient));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Обрабатывает текстовую команду пользователя и возвращает безопасный текст ответа.
    /// </summary>
    public async Task<string> HandleAsync(
        long botUserId,
        long botChatId,
        string? botUsername,
        string? messageText,
        CancellationToken cancellationToken = default)
    {
        var command = ParsedBotCommand.TryParse(messageText);
        if (command is null)
        {
            return "Не удалось распознать команду. Отправьте /help для списка доступных команд.";
        }

        return command.Name switch
        {
            "/start" => await HandleStartAsync(botUserId, botChatId, botUsername, command.Args, cancellationToken),
            "/help" => BuildHelpText(),
            "/projects" => await HandleProjectsAsync(botUserId, command.Args, cancellationToken),
            "/project" => await HandleProjectAsync(botUserId, command.Args, cancellationToken),
            "/analyses" => await HandleAnalysesAsync(botUserId, command.Args, cancellationToken),
            "/analysis" => await HandleAnalysisByIdAsync(botUserId, command.Args, cancellationToken),
            "/latest" => await HandleLatestAsync(botUserId, command.Args, cancellationToken),
            "/analyze" => await HandleAnalyzeAsync(botUserId, command.Args, cancellationToken),
            "/status" => await HandleStatusAsync(botUserId, command.Args, cancellationToken),
            "/unlink" => await HandleUnlinkAsync(botUserId, cancellationToken),
            _ => $"Неизвестная команда {command.Name}. Отправьте /help для просмотра доступных команд."
        };
    }

    private async Task<string> HandleStartAsync(
        long botUserId,
        long botChatId,
        string? botUsername,
        string[] args,
        CancellationToken cancellationToken)
    {
        if (args.Length == 0)
        {
            return """
                Добро пожаловать в NetScope Bot!

                Для привязки учётной записи создайте одноразовый токен в NetScope (POST /api/auth/me/bot/link-token) и перейдите по полученной ссылке либо отправьте /start <токен>.

                Список доступных команд: /help
                """.Trim();
        }

        var token = args[0].Trim();
        if (string.IsNullOrWhiteSpace(token))
        {
            return "Передан пустой токен привязки. Создайте новый токен в NetScope и повторите попытку.";
        }

        // Важно: сам токен привязки никогда не записывается в логи.
        _logger.LogInformation(
            "Получен запрос привязки Bot-аккаунта (BotUserId={BotUserId}, BotChatId={BotChatId}).",
            botUserId,
            botChatId);

        var result = await _backendClient.RedeemLinkTokenAsync(
            new RedeemBotLinkTokenDto
            {
                Token = token,
                BotUserId = botUserId,
                BotChatId = botChatId,
                BotUsername = botUsername
            },
            cancellationToken);

        if (!result.IsSuccess)
        {
            _logger.LogWarning(
                "Ошибка привязки Bot-аккаунта (BotUserId={BotUserId}, StatusCode={StatusCode}, ErrorCode={ErrorCode}).",
                botUserId,
                (int)result.Error!.StatusCode,
                result.Error.Code);

            return FormatLinkError(result.Error);
        }

        _logger.LogInformation(
            "Bot-аккаунт успешно привязан (BotUserId={BotUserId}, IsNotificationsEnabled={IsNotificationsEnabled}).",
            botUserId,
            result.Value?.IsNotificationsEnabled);

        return "Аккаунт NetScope успешно привязан! Теперь вы можете просматривать проекты, запускать анализы и получать уведомления. Отправьте /help для списка команд.";
    }

    private async Task<string> HandleProjectsAsync(
        long botUserId,
        string[] args,
        CancellationToken cancellationToken)
    {
        var page = 1;
        if (args.Length > 0 && (!int.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out page) || page < 1))
        {
            return "Использование: /projects [номер_страницы>=1]";
        }

        var result = await _backendClient.GetProjectsAsync(botUserId, page, DefaultProjectsPageSize, cancellationToken);
        if (!result.IsSuccess)
        {
            return FormatApiError(result.Error!);
        }

        var items = result.Value!.Items ?? [];
        if (items.Count == 0)
        {
            return page == 1
                ? "У вас пока нет доступных проектов в NetScope."
                : $"На странице {page} проекты не найдены.";
        }

        var sb = new StringBuilder();
        sb.AppendLine($"Ваши проекты (страница {result.Value.Page ?? page}, всего: {result.Value.TotalCount ?? items.Count}):");

        foreach (var project in items)
        {
            sb.AppendLine($"• [ID {project.Id}] {project.Name} — {project.RepoUrl}");
        }

        return sb.ToString().TrimEnd();
    }

    private async Task<string> HandleProjectAsync(
        long botUserId,
        string[] args,
        CancellationToken cancellationToken)
    {
        if (args.Length < 1)
        {
            return "Использование: /project <ID или имя проекта>";
        }

        var selector = string.Join(' ', args);
        var result = await _backendClient.GetProjectAsync(botUserId, selector, cancellationToken);
        if (!result.IsSuccess)
        {
            return FormatApiError(result.Error!);
        }

        var project = result.Value!;
        return $"Проект: {project.Name}\nID: {project.Id}\nРепозиторий: {project.RepoUrl}";
    }

    private async Task<string> HandleAnalysesAsync(
        long botUserId,
        string[] args,
        CancellationToken cancellationToken)
    {
        if (args.Length < 1)
        {
            return "Использование: /analyses <ID или имя проекта> [страница]";
        }

        var selector = string.Join(' ', args);
        var page = 1;
        if (args.Length >= 2 && int.TryParse(args[^1], NumberStyles.None, CultureInfo.InvariantCulture, out var parsedPage) && parsedPage > 0)
        {
            selector = string.Join(' ', args[..^1]);
            page = parsedPage;
        }

        var result = await _backendClient.GetProjectAnalysesAsync(botUserId, selector, page, DefaultAnalysesPageSize, cancellationToken);
        if (!result.IsSuccess)
        {
            return FormatApiError(result.Error!);
        }

        var items = result.Value!.Items ?? [];
        if (items.Count == 0)
        {
            return "Для указанного проекта анализы не найдены.";
        }

        var sb = new StringBuilder();
        sb.AppendLine($"История анализов проекта '{selector}' (страница {result.Value.Page ?? page}, всего: {result.Value.TotalCount ?? items.Count}):");

        foreach (var analysis in items)
        {
            var shortHash = ShortenCommitHash(analysis.CommitHash);
            var timestamp = analysis.CreatedAt?.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture) ?? "—";
            sb.AppendLine($"• #{analysis.Id} | {analysis.Status} | коммит {shortHash} | {timestamp}");
        }

        return sb.ToString().TrimEnd();
    }

    private async Task<string> HandleAnalysisByIdAsync(
        long botUserId,
        string[] args,
        CancellationToken cancellationToken)
    {
        if (args.Length < 2
            || !int.TryParse(args[^1], NumberStyles.None, CultureInfo.InvariantCulture, out var analysisId)
            || analysisId <= 0)
        {
            return "Использование: /analysis <ID или имя проекта> <ID анализа>";
        }

        var selector = string.Join(' ', args[..^1]);
        var result = await _backendClient.GetProjectAnalysisByIdAsync(botUserId, selector, analysisId, cancellationToken);
        if (!result.IsSuccess)
        {
            return FormatApiError(result.Error!);
        }

        return FormatAnalysisCard($"Анализ #{analysisId} проекта '{selector}':", result.Value!);
    }

    private async Task<string> HandleLatestAsync(
        long botUserId,
        string[] args,
        CancellationToken cancellationToken)
    {
        if (args.Length < 1)
        {
            return "Использование: /latest <ID или имя проекта>";
        }

        var selector = string.Join(' ', args);
        var result = await _backendClient.GetLatestProjectAnalysisAsync(botUserId, selector, cancellationToken);
        if (!result.IsSuccess)
        {
            return FormatApiError(result.Error!);
        }

        return FormatAnalysisCard($"Последний анализ проекта '{selector}':", result.Value!);
    }

    private async Task<string> HandleAnalyzeAsync(
        long botUserId,
        string[] args,
        CancellationToken cancellationToken)
    {
        if (args.Length < 1)
        {
            return "Использование: /analyze <ID или имя проекта> [commitHash]";
        }

        var selector = string.Join(' ', args);
        var request = new CreateProjectAnalysisDto();
        if (args.Length >= 2 && CommitHashRegex().IsMatch(args[^1]))
        {
            selector = string.Join(' ', args[..^1]);
            request.CommitHash = args[^1];
        }

        var result = await _backendClient.StartProjectAnalysisAsync(botUserId, selector, request, cancellationToken);
        if (!result.IsSuccess)
        {
            return FormatApiError(result.Error!);
        }

        var analysis = result.Value!;
        return $"Анализ поставлен в очередь!\nПроект: {selector}\nID анализа: #{analysis.Id}\nСтатус: {analysis.Status}\nКоммит ID: {analysis.CommitId}";
    }

    private async Task<string> HandleStatusAsync(
        long botUserId,
        string[] args,
        CancellationToken cancellationToken)
    {
        if (args.Length < 1)
        {
            return "Использование: /status <ID или имя проекта>";
        }

        var selector = string.Join(' ', args);
        var result = await _backendClient.GetLatestProjectAnalysisAsync(botUserId, selector, cancellationToken);
        if (!result.IsSuccess)
        {
            return FormatApiError(result.Error!);
        }

        var analysis = result.Value!;
        return $"Статус последнего анализа проекта '{selector}': #{analysis.Id} — {analysis.Status}";
    }

    private async Task<string> HandleUnlinkAsync(
        long botUserId,
        CancellationToken cancellationToken)
    {
        var result = await _backendClient.UnlinkAccountAsync(botUserId, cancellationToken);
        if (!result.IsSuccess)
        {
            return FormatApiError(result.Error!);
        }

        _logger.LogInformation("Bot-аккаунт успешно отвязан по команде пользователя (BotUserId={BotUserId}).", botUserId);

        return "Ваш Telegram-аккаунт отвязан от NetScope. Все ожидающие уведомления отменены.";
    }

    private static string FormatAnalysisCard(string title, AnalysisDto analysis)
    {
        var results = analysis.Results ?? [];
        var critical = results.Count(r => r.Severity == Severity.Critical);
        var error = results.Count(r => r.Severity == Severity.Error);
        var warning = results.Count(r => r.Severity == Severity.Warning);
        var info = results.Count(r => r.Severity == Severity.Info);

        var sb = new StringBuilder();
        sb.AppendLine(title);
        sb.AppendLine($"ID: #{analysis.Id}");
        sb.AppendLine($"Статус: {analysis.Status}");
        sb.AppendLine($"Коммит ID: {analysis.CommitId}");

        if (analysis.CompletedAt.HasValue)
        {
            sb.AppendLine($"Завершён: {analysis.CompletedAt.Value.UtcDateTime:yyyy-MM-dd HH:mm:ss 'UTC'}");
        }

        if (analysis.Status == AnalysisStatus.Completed)
        {
            sb.AppendLine($"Замечаний: {results.Count} (Critical: {critical}, Error: {error}, Warning: {warning}, Info: {info})");

            if (results.Count > 0)
            {
                sb.AppendLine("Первые замечания:");
                foreach (var finding in results.Take(MaxDisplayedFindings))
                {
                    sb.AppendLine($"• [{finding.Severity}] {finding.Rule} — {finding.FilePath}:{finding.LineNumber}");
                }

                var remaining = results.Count - MaxDisplayedFindings;
                if (remaining > 0)
                {
                    sb.AppendLine($"… и ещё {remaining}.");
                }
            }
        }
        else if (analysis.Status == AnalysisStatus.Failed && !string.IsNullOrWhiteSpace(analysis.ErrorMessage))
        {
            sb.AppendLine($"Причина сбоя: {analysis.ErrorMessage}");
        }

        return sb.ToString().TrimEnd();
    }

    private static string BuildHelpText() => """
        Доступные команды NetScope Bot:
        /start [токен] — приветствие или привязка аккаунта по одноразовому токену
        /help — показать эту справку
        /projects [страница] — список ваших проектов
        /project <ID или имя> — сведения о проекте
        /analyses <ID или имя> [страница] — история анализов проекта
        /analysis <ID или имя> <ID анализа> — подробности анализа по ID
        /latest <ID или имя> — подробности последнего анализа
        /analyze <ID или имя> [commitHash] — запустить новый анализ
        /status <ID или имя> — текущий статус последнего анализа
        /unlink — отвязать Telegram-аккаунт от NetScope
        """.Trim();

    private static string FormatLinkError(BackendApiError error) => error.Code switch
    {
        "INVALID_BOT_LINK_TOKEN" => "Токен привязки недействителен или не найден. Создайте новый токен в NetScope.",
        "BOT_LINK_TOKEN_EXPIRED" => "Срок действия токена привязки истёк. Создайте новый токен в NetScope.",
        "BOT_LINK_TOKEN_ALREADY_USED" => "Этот токен привязки уже был использован. Создайте новый токен в NetScope.",
        "BOT_LINK_TOKEN_REVOKED" => "Этот токен привязки был отозван. Используйте самый свежий токен.",
        "BOT_ACCOUNT_ALREADY_LINKED" => "У пользователя NetScope уже привязан другой Telegram-аккаунт. Сначала выполните отвязку в NetScope.",
        "BOT_USER_ALREADY_LINKED" => "Этот Telegram-аккаунт уже привязан к другому пользователю NetScope.",
        _ => FormatApiError(error)
    };

    private static string FormatApiError(BackendApiError error) => error.Code switch
    {
        "BOT_ACCOUNT_NOT_FOUND" => "Ваш Telegram-аккаунт не привязан к NetScope. Выполните привязку через /start <токен>.",
        "PROJECT_NOT_FOUND" => "Проект не найден.",
        "PROJECT_SELECTOR_AMBIGUOUS" => "Найдено несколько проектов с таким именем. Укажите числовой ID проекта.",
        "COMMIT_NOT_FOUND" => "Указанный коммит не найден в проекте.",
        "COMMIT_HASH_AMBIGUOUS" or "COMMIT_SELECTOR_AMBIGUOUS" => "Найдено несколько коммитов по указанному селектору. Уточните хэш коммита.",
        "INVALID_REPO_URL" => "Некорректный URL репозитория проекта.",
        "VALIDATION_FAILED" when !string.IsNullOrWhiteSpace(error.Message) => $"Ошибка валидации: {error.Message}",
        "VALIDATION_FAILED" => "Некорректные параметры запроса.",
        "NO_COMMITS_IN_PROJECT" => "В проекте отсутствуют коммиты для запуска анализа.",
        "ANALYSIS_NOT_FOUND" => "Анализы для этого проекта пока не найдены.",
        "ANALYSIS_ALREADY_QUEUED" => "Анализ для этого коммита уже находится в очереди или выполняется.",
        "FORBIDDEN" => "У вас нет доступа к этому ресурсу.",
        "RATE_LIMIT_EXCEEDED" => "Слишком много запросов. Пожалуйста, попробуйте чуть позже.",
        "BACKEND_UNAVAILABLE" or "REQUEST_TIMEOUT" => "Сервис NetScope временно недоступен. Попробуйте позже.",
        _ when error.StatusCode == HttpStatusCode.Unauthorized => "Ошибка сервисной авторизации Bot в Backend. Обратитесь к администратору.",
        _ => "Не удалось выполнить запрос к NetScope. Попробуйте позже."
    };

    private static string ShortenCommitHash(string? hash)
    {
        if (string.IsNullOrWhiteSpace(hash))
        {
            return "—";
        }

        return hash.Length > 8 ? hash[..8] : hash;
    }
}
