using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using NetScope.Bot.Api;
using NetScope.Bot.Api.Contracts;
using Telegram.Bot.Types.ReplyMarkups;

namespace NetScope.Bot.Commands;

/// <summary>
/// Обработчик текстовых команд и интерактивных callback-кнопок NetScope Telegram Bot.
/// </summary>
public sealed partial class BotCommandHandler
{
    private const int DefaultProjectsPageSize = 20;
    private const int InteractiveProjectsPageSize = 6;
    private const int DefaultAnalysesPageSize = 10;
    private const int InteractiveAnalysesPageSize = 6;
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
    /// Обрабатывает текстовую команду пользователя и возвращает только текст ответа (обратная совместимость).
    /// </summary>
    public async Task<string> HandleAsync(
        long botUserId,
        long botChatId,
        string? botUsername,
        string? messageText,
        CancellationToken cancellationToken = default)
    {
        var response = await HandleCommandAsync(botUserId, botChatId, botUsername, messageText, cancellationToken);
        return response.Text;
    }

    /// <summary>
    /// Обрабатывает текстовую команду пользователя и возвращает текст ответа с inline-клавиатурой.
    /// </summary>
    public async Task<BotResponse> HandleCommandAsync(
        long botUserId,
        long botChatId,
        string? botUsername,
        string? messageText,
        CancellationToken cancellationToken = default)
    {
        var command = ParsedBotCommand.TryParse(messageText);
        if (command is null)
        {
            return new BotResponse(
                "Не удалось распознать команду. Отправьте /help или воспользуйтесь кнопками ниже.",
                BuildQuickNavigationKeyboard());
        }

        return command.Name switch
        {
            "/start" => await HandleStartAsync(botUserId, botChatId, botUsername, command.Args, cancellationToken),
            "/menu" => BuildMainMenuResponse(),
            "/help" => BuildHelpResponse(),
            "/projects" => await HandleProjectsCommandAsync(botUserId, command.Args, cancellationToken),
            "/project" => await HandleProjectCommandAsync(botUserId, command.Args, cancellationToken),
            "/analyses" => await HandleAnalysesCommandAsync(botUserId, command.Args, cancellationToken),
            "/analysis" => await HandleAnalysisByIdCommandAsync(botUserId, command.Args, cancellationToken),
            "/latest" => await HandleLatestCommandAsync(botUserId, command.Args, cancellationToken),
            "/analyze" => await HandleAnalyzeCommandAsync(botUserId, command.Args, cancellationToken),
            "/status" => await HandleStatusCommandAsync(botUserId, command.Args, cancellationToken),
            "/unlink" => await HandleUnlinkAsync(botUserId, cancellationToken),
            _ => new BotResponse(
                $"Неизвестная команда {command.Name}. Отправьте /help для просмотра доступных команд.",
                BuildQuickNavigationKeyboard())
        };
    }

    /// <summary>
    /// Обрабатывает нажатие inline-кнопки Telegram (<c>CallbackQuery</c>).
    /// </summary>
    public async Task<BotResponse> HandleCallbackAsync(
        long botUserId,
        long botChatId,
        string? botUsername,
        string? callbackData,
        CancellationToken cancellationToken = default)
    {
        var parsed = BotCallbackData.TryParse(callbackData);
        if (parsed is null)
        {
            _logger.LogWarning("Получен некорректный callback_data (BotUserId={BotUserId}).", botUserId);
            return new BotResponse(
                "Не удалось распознать действие кнопки. Откройте главное меню.",
                BuildMainMenuKeyboard(),
                CallbackToast: "Действие устарело");
        }

        return parsed.Action switch
        {
            BotCallbackAction.Menu => BuildMainMenuResponse(),
            BotCallbackAction.Help => BuildHelpResponse(),
            BotCallbackAction.Projects => await HandleProjectsPageAsync(botUserId, parsed.Page, InteractiveProjectsPageSize, cancellationToken),
            BotCallbackAction.Project => await HandleProjectByIdAsync(botUserId, parsed.ProjectId, cancellationToken),
            BotCallbackAction.Analyses => await HandleAnalysesPageAsync(botUserId, parsed.ProjectId, parsed.Page, InteractiveAnalysesPageSize, cancellationToken),
            BotCallbackAction.Analysis => await HandleAnalysisCardAsync(botUserId, parsed.ProjectId, parsed.AnalysisId, cancellationToken),
            BotCallbackAction.Latest => await HandleLatestByProjectIdAsync(botUserId, parsed.ProjectId, cancellationToken),
            BotCallbackAction.RunAnalysis => await HandleRunAnalysisByProjectIdAsync(botUserId, parsed.ProjectId, cancellationToken),
            BotCallbackAction.UnlinkAsk => new BotResponse(
                "Вы уверены, что хотите отвязать Telegram-аккаунт от NetScope? Все ожидающие уведомления будут отменены.",
                BuildUnlinkConfirmKeyboard()),
            BotCallbackAction.UnlinkConfirm => await HandleUnlinkAsync(botUserId, cancellationToken, toast: "Аккаунт отвязан"),
            BotCallbackAction.UnlinkCancel => BuildMainMenuResponse(toast: "Отвязка отменена"),
            _ => BuildMainMenuResponse()
        };
    }

    private async Task<BotResponse> HandleStartAsync(
        long botUserId,
        long botChatId,
        string? botUsername,
        string[] args,
        CancellationToken cancellationToken)
    {
        if (args.Length == 0)
        {
            const string welcomeText = """
                Добро пожаловать в NetScope Bot!

                Чтобы привязать учётную запись NetScope:
                1. Откройте NetScope Desktop → Аккаунт → Telegram-бот → Подключить (или выполните `netscope bot link` в CLI).
                2. Перейдите по полученной ссылке или отправьте /start <токен>.

                Список команд: /help или воспользуйтесь кнопками ниже.
                """;

            return new BotResponse(welcomeText.Trim(), BuildQuickNavigationKeyboard());
        }

        var token = args[0].Trim();
        if (string.IsNullOrWhiteSpace(token))
        {
            return new BotResponse(
                "Передан пустой токен привязки. Создайте новый токен в NetScope и повторите попытку.",
                BuildQuickNavigationKeyboard());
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

            return new BotResponse(FormatLinkError(result.Error), BuildQuickNavigationKeyboard());
        }

        _logger.LogInformation(
            "Bot-аккаунт успешно привязан (BotUserId={BotUserId}, IsNotificationsEnabled={IsNotificationsEnabled}).",
            botUserId,
            result.Value?.IsNotificationsEnabled);

        return new BotResponse(
            "Аккаунт NetScope успешно привязан! Теперь вы можете просматривать проекты, запускать анализы и получать уведомления. Отправьте /help для списка команд.",
            new InlineKeyboardMarkup(
            [
                [InlineKeyboardButton.WithCallbackData("📂 Мои проекты", BotCallbackData.Projects(1))],
                [InlineKeyboardButton.WithCallbackData("🏠 Главное меню", BotCallbackData.Menu())]
            ]));
    }

    private async Task<BotResponse> HandleProjectsCommandAsync(
        long botUserId,
        string[] args,
        CancellationToken cancellationToken)
    {
        var page = 1;
        if (args.Length > 0 && (!int.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out page) || page < 1))
        {
            return new BotResponse("Использование: /projects [номер_страницы>=1]", BuildMenuOnlyKeyboard());
        }

        return await HandleProjectsPageAsync(botUserId, page, DefaultProjectsPageSize, cancellationToken);
    }

    private async Task<BotResponse> HandleProjectsPageAsync(
        long botUserId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var result = await _backendClient.GetProjectsAsync(botUserId, page, pageSize, cancellationToken);
        if (!result.IsSuccess)
        {
            return new BotResponse(FormatApiError(result.Error!), BuildMenuOnlyKeyboard());
        }

        var items = result.Value!.Items ?? [];
        var resolvedPage = result.Value.Page ?? page;
        var totalCount = result.Value.TotalCount ?? items.Count;

        if (items.Count == 0)
        {
            var emptyText = resolvedPage == 1
                ? "У вас пока нет доступных проектов в NetScope."
                : $"На странице {resolvedPage} проекты не найдены.";

            return new BotResponse(emptyText, BuildMenuOnlyKeyboard());
        }

        var totalPages = Math.Max(1, (int)Math.Ceiling((double)totalCount / pageSize));
        var sb = new StringBuilder();
        sb.AppendLine($"Ваши проекты (страница {resolvedPage} из {totalPages}, всего: {totalCount}):");

        var rows = new List<InlineKeyboardButton[]>();
        foreach (var project in items)
        {
            sb.AppendLine($"• [ID {project.Id}] {project.Name} — {project.RepoUrl}");
            if (project.Id is > 0)
            {
                var label = TruncateButtonLabel($"📁 {project.Name ?? $"Проект #{project.Id}"}");
                rows.Add([InlineKeyboardButton.WithCallbackData(label, BotCallbackData.Project(project.Id.Value))]);
            }
        }

        var navRow = new List<InlineKeyboardButton>();
        if (resolvedPage > 1)
        {
            navRow.Add(InlineKeyboardButton.WithCallbackData("⬅️ Назад", BotCallbackData.Projects(resolvedPage - 1)));
        }
        if (resolvedPage < totalPages)
        {
            navRow.Add(InlineKeyboardButton.WithCallbackData("Вперёд ➡️", BotCallbackData.Projects(resolvedPage + 1)));
        }
        if (navRow.Count > 0)
        {
            rows.Add([.. navRow]);
        }

        rows.Add([InlineKeyboardButton.WithCallbackData("🏠 Меню", BotCallbackData.Menu())]);
        return new BotResponse(sb.ToString().TrimEnd(), new InlineKeyboardMarkup(rows));
    }

    private async Task<BotResponse> HandleProjectCommandAsync(
        long botUserId,
        string[] args,
        CancellationToken cancellationToken)
    {
        if (args.Length < 1)
        {
            return new BotResponse("Использование: /project <ID или имя проекта>", BuildMenuOnlyKeyboard());
        }

        var selector = string.Join(' ', args);
        var result = await _backendClient.GetProjectAsync(botUserId, selector, cancellationToken);
        if (!result.IsSuccess)
        {
            return new BotResponse(FormatApiError(result.Error!), BuildMenuOnlyKeyboard());
        }

        var project = result.Value!;
        return BuildProjectCardResponse(project);
    }

    private async Task<BotResponse> HandleProjectByIdAsync(
        long botUserId,
        int projectId,
        CancellationToken cancellationToken)
    {
        var result = await _backendClient.GetProjectAsync(botUserId, projectId.ToString(CultureInfo.InvariantCulture), cancellationToken);
        if (!result.IsSuccess)
        {
            return new BotResponse(FormatApiError(result.Error!), BuildBackToProjectsKeyboard());
        }

        return BuildProjectCardResponse(result.Value!);
    }

    private async Task<BotResponse> HandleAnalysesCommandAsync(
        long botUserId,
        string[] args,
        CancellationToken cancellationToken)
    {
        if (args.Length < 1)
        {
            return new BotResponse("Использование: /analyses <ID или имя проекта> [страница]", BuildMenuOnlyKeyboard());
        }

        var selector = string.Join(' ', args);
        var page = 1;
        if (args.Length >= 2 && int.TryParse(args[^1], NumberStyles.None, CultureInfo.InvariantCulture, out var parsedPage) && parsedPage > 0)
        {
            selector = string.Join(' ', args[..^1]);
            page = parsedPage;
        }

        var numericProjectId = int.TryParse(selector, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedPid) && parsedPid > 0
            ? parsedPid
            : 0;

        return await HandleAnalysesListCoreAsync(botUserId, selector, numericProjectId, page, DefaultAnalysesPageSize, cancellationToken);
    }

    private async Task<BotResponse> HandleAnalysesPageAsync(
        long botUserId,
        int projectId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        return await HandleAnalysesListCoreAsync(
            botUserId,
            projectId.ToString(CultureInfo.InvariantCulture),
            projectId,
            page,
            pageSize,
            cancellationToken);
    }

    private async Task<BotResponse> HandleAnalysesListCoreAsync(
        long botUserId,
        string selector,
        int projectId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var result = await _backendClient.GetProjectAnalysesAsync(botUserId, selector, page, pageSize, cancellationToken);
        if (!result.IsSuccess)
        {
            return new BotResponse(FormatApiError(result.Error!), BuildBackToProjectsKeyboard());
        }

        var items = result.Value!.Items ?? [];
        var resolvedPage = result.Value.Page ?? page;
        var totalCount = result.Value.TotalCount ?? items.Count;

        if (items.Count == 0)
        {
            var markup = projectId > 0
                ? new InlineKeyboardMarkup([
                    [InlineKeyboardButton.WithCallbackData("▶️ Запустить анализ", BotCallbackData.RunAnalysis(projectId))],
                    [InlineKeyboardButton.WithCallbackData("⬅️ К проекту", BotCallbackData.Project(projectId))]
                ])
                : BuildBackToProjectsKeyboard();

            return new BotResponse("Для указанного проекта анализы не найдены.", markup);
        }

        var totalPages = Math.Max(1, (int)Math.Ceiling((double)totalCount / pageSize));
        var sb = new StringBuilder();
        sb.AppendLine($"История анализов проекта '{selector}' (страница {resolvedPage} из {totalPages}, всего: {totalCount}):");

        var rows = new List<InlineKeyboardButton[]>();
        foreach (var analysis in items)
        {
            var shortHash = ShortenCommitHash(analysis.CommitHash);
            var timestamp = analysis.CreatedAt?.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture) ?? "—";
            var emoji = GetStatusEmoji(analysis.Status);
            sb.AppendLine($"• {emoji} #{analysis.Id} | {analysis.Status} | коммит {shortHash} | {timestamp}");

            if (projectId > 0 && analysis.Id is > 0)
            {
                var label = TruncateButtonLabel($"{emoji} #{analysis.Id} • {shortHash}");
                rows.Add([InlineKeyboardButton.WithCallbackData(label, BotCallbackData.Analysis(projectId, analysis.Id.Value))]);
            }
        }

        if (projectId > 0)
        {
            var navRow = new List<InlineKeyboardButton>();
            if (resolvedPage > 1)
            {
                navRow.Add(InlineKeyboardButton.WithCallbackData("⬅️ Назад", BotCallbackData.Analyses(projectId, resolvedPage - 1)));
            }
            if (resolvedPage < totalPages)
            {
                navRow.Add(InlineKeyboardButton.WithCallbackData("Вперёд ➡️", BotCallbackData.Analyses(projectId, resolvedPage + 1)));
            }
            if (navRow.Count > 0)
            {
                rows.Add([.. navRow]);
            }

            rows.Add([InlineKeyboardButton.WithCallbackData("⬅️ К проекту", BotCallbackData.Project(projectId))]);
        }
        else
        {
            rows.Add([InlineKeyboardButton.WithCallbackData("📂 Мои проекты", BotCallbackData.Projects(1))]);
        }

        return new BotResponse(sb.ToString().TrimEnd(), new InlineKeyboardMarkup(rows));
    }

    private async Task<BotResponse> HandleAnalysisByIdCommandAsync(
        long botUserId,
        string[] args,
        CancellationToken cancellationToken)
    {
        if (args.Length < 2
            || !int.TryParse(args[^1], NumberStyles.None, CultureInfo.InvariantCulture, out var analysisId)
            || analysisId <= 0)
        {
            return new BotResponse("Использование: /analysis <ID или имя проекта> <ID анализа>", BuildMenuOnlyKeyboard());
        }

        var selector = string.Join(' ', args[..^1]);
        var result = await _backendClient.GetProjectAnalysisByIdAsync(botUserId, selector, analysisId, cancellationToken);
        if (!result.IsSuccess)
        {
            return new BotResponse(FormatApiError(result.Error!), BuildBackToProjectsKeyboard());
        }

        var numericProjectId = int.TryParse(selector, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedPid) && parsedPid > 0
            ? parsedPid
            : 0;

        return new BotResponse(
            FormatAnalysisCard($"Анализ #{analysisId} проекта '{selector}':", result.Value!),
            numericProjectId > 0
                ? BuildAnalysisCardKeyboard(numericProjectId, analysisId)
                : BuildBackToProjectsKeyboard());
    }

    private async Task<BotResponse> HandleAnalysisCardAsync(
        long botUserId,
        int projectId,
        int analysisId,
        CancellationToken cancellationToken)
    {
        var selector = projectId.ToString(CultureInfo.InvariantCulture);
        var result = await _backendClient.GetProjectAnalysisByIdAsync(botUserId, selector, analysisId, cancellationToken);
        if (!result.IsSuccess)
        {
            return new BotResponse(FormatApiError(result.Error!), BuildBackToProjectKeyboard(projectId));
        }

        return new BotResponse(
            FormatAnalysisCard($"Анализ #{analysisId} (проект #{projectId}):", result.Value!),
            BuildAnalysisCardKeyboard(projectId, analysisId));
    }

    private async Task<BotResponse> HandleLatestCommandAsync(
        long botUserId,
        string[] args,
        CancellationToken cancellationToken)
    {
        if (args.Length < 1)
        {
            return new BotResponse("Использование: /latest <ID или имя проекта>", BuildMenuOnlyKeyboard());
        }

        var selector = string.Join(' ', args);
        var result = await _backendClient.GetLatestProjectAnalysisAsync(botUserId, selector, cancellationToken);
        if (!result.IsSuccess)
        {
            return new BotResponse(FormatApiError(result.Error!), BuildBackToProjectsKeyboard());
        }

        var numericProjectId = int.TryParse(selector, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedPid) && parsedPid > 0
            ? parsedPid
            : 0;
        var analysis = result.Value!;

        return new BotResponse(
            FormatAnalysisCard($"Последний анализ проекта '{selector}':", analysis),
            numericProjectId > 0
                ? BuildAnalysisCardKeyboard(numericProjectId, analysis.Id ?? 0)
                : BuildBackToProjectsKeyboard());
    }

    private async Task<BotResponse> HandleLatestByProjectIdAsync(
        long botUserId,
        int projectId,
        CancellationToken cancellationToken)
    {
        var selector = projectId.ToString(CultureInfo.InvariantCulture);
        var result = await _backendClient.GetLatestProjectAnalysisAsync(botUserId, selector, cancellationToken);
        if (!result.IsSuccess)
        {
            return new BotResponse(FormatApiError(result.Error!), BuildBackToProjectKeyboard(projectId));
        }

        var analysis = result.Value!;
        return new BotResponse(
            FormatAnalysisCard($"Последний анализ (проект #{projectId}):", analysis),
            BuildAnalysisCardKeyboard(projectId, analysis.Id ?? 0));
    }

    private async Task<BotResponse> HandleAnalyzeCommandAsync(
        long botUserId,
        string[] args,
        CancellationToken cancellationToken)
    {
        if (args.Length < 1)
        {
            return new BotResponse("Использование: /analyze <ID или имя проекта> [commitHash]", BuildMenuOnlyKeyboard());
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
            return new BotResponse(FormatApiError(result.Error!), BuildBackToProjectsKeyboard());
        }

        var analysis = result.Value!;
        var numericProjectId = int.TryParse(selector, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedPid) && parsedPid > 0
            ? parsedPid
            : 0;

        var markup = numericProjectId > 0 && analysis.Id is > 0
            ? BuildQueuedAnalysisKeyboard(numericProjectId, analysis.Id.Value)
            : BuildBackToProjectsKeyboard();

        return new BotResponse(
            $"Анализ поставлен в очередь!\nПроект: {selector}\nID анализа: #{analysis.Id}\nСтатус: {analysis.Status}\nКоммит ID: {analysis.CommitId}",
            markup);
    }

    private async Task<BotResponse> HandleRunAnalysisByProjectIdAsync(
        long botUserId,
        int projectId,
        CancellationToken cancellationToken)
    {
        var selector = projectId.ToString(CultureInfo.InvariantCulture);
        var result = await _backendClient.StartProjectAnalysisAsync(botUserId, selector, new CreateProjectAnalysisDto(), cancellationToken);
        if (!result.IsSuccess)
        {
            return new BotResponse(
                FormatApiError(result.Error!),
                BuildBackToProjectKeyboard(projectId),
                CallbackToast: "Не удалось запустить анализ");
        }

        var analysis = result.Value!;
        var markup = analysis.Id is > 0
            ? BuildQueuedAnalysisKeyboard(projectId, analysis.Id.Value)
            : BuildBackToProjectKeyboard(projectId);

        return new BotResponse(
            $"⏳ Анализ поставлен в очередь!\nПроект: #{projectId}\nID анализа: #{analysis.Id}\nСтатус: {analysis.Status}\nКоммит ID: {analysis.CommitId}",
            markup,
            CallbackToast: "Анализ поставлен в очередь");
    }

    private async Task<BotResponse> HandleStatusCommandAsync(
        long botUserId,
        string[] args,
        CancellationToken cancellationToken)
    {
        if (args.Length < 1)
        {
            return new BotResponse("Использование: /status <ID или имя проекта>", BuildMenuOnlyKeyboard());
        }

        var selector = string.Join(' ', args);
        var result = await _backendClient.GetLatestProjectAnalysisAsync(botUserId, selector, cancellationToken);
        if (!result.IsSuccess)
        {
            return new BotResponse(FormatApiError(result.Error!), BuildBackToProjectsKeyboard());
        }

        var analysis = result.Value!;
        var emoji = GetStatusEmoji(analysis.Status);
        var numericProjectId = int.TryParse(selector, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedPid) && parsedPid > 0
            ? parsedPid
            : 0;

        var markup = numericProjectId > 0 && analysis.Id is > 0
            ? BuildAnalysisCardKeyboard(numericProjectId, analysis.Id.Value)
            : BuildBackToProjectsKeyboard();

        return new BotResponse(
            $"{emoji} Статус последнего анализа проекта '{selector}': #{analysis.Id} — {analysis.Status}",
            markup);
    }

    private async Task<BotResponse> HandleUnlinkAsync(
        long botUserId,
        CancellationToken cancellationToken,
        string? toast = null)
    {
        var result = await _backendClient.UnlinkAccountAsync(botUserId, cancellationToken);
        if (!result.IsSuccess)
        {
            return new BotResponse(FormatApiError(result.Error!), BuildMenuOnlyKeyboard());
        }

        _logger.LogInformation("Bot-аккаунт успешно отвязан по команде пользователя (BotUserId={BotUserId}).", botUserId);

        return new BotResponse(
            "Ваш Telegram-аккаунт отвязан от NetScope. Все ожидающие уведомления отменены.",
            BuildMenuOnlyKeyboard(),
            CallbackToast: toast);
    }

    private static BotResponse BuildMainMenuResponse(string? toast = null) => new(
        "🏠 Главное меню NetScope Bot\n\nВыберите раздел ниже или используйте текстовые команды (/help).",
        BuildMainMenuKeyboard(),
        CallbackToast: toast);

    private static BotResponse BuildHelpResponse() => new(
        BuildHelpText(),
        new InlineKeyboardMarkup(
        [
            [InlineKeyboardButton.WithCallbackData("📂 Мои проекты", BotCallbackData.Projects(1))],
            [InlineKeyboardButton.WithCallbackData("🏠 Главное меню", BotCallbackData.Menu())]
        ]));

    private static BotResponse BuildProjectCardResponse(ProjectDto project)
    {
        var text = $"📁 Проект: {project.Name}\nID: {project.Id}\nРепозиторий: {project.RepoUrl}";
        if (project.Id is not > 0)
        {
            return new BotResponse(text, BuildBackToProjectsKeyboard());
        }

        var pid = project.Id.Value;
        var markup = new InlineKeyboardMarkup(
        [
            [
                InlineKeyboardButton.WithCallbackData("▶️ Запустить анализ", BotCallbackData.RunAnalysis(pid)),
                InlineKeyboardButton.WithCallbackData("📊 Последний анализ", BotCallbackData.Latest(pid))
            ],
            [
                InlineKeyboardButton.WithCallbackData("📋 История анализов", BotCallbackData.Analyses(pid, 1))
            ],
            [
                InlineKeyboardButton.WithCallbackData("⬅️ К проектам", BotCallbackData.Projects(1))
            ]
        ]);

        return new BotResponse(text, markup);
    }

    private static InlineKeyboardMarkup BuildMainMenuKeyboard() => new(
    [
        [InlineKeyboardButton.WithCallbackData("📂 Мои проекты", BotCallbackData.Projects(1))],
        [
            InlineKeyboardButton.WithCallbackData("❓ Помощь", BotCallbackData.Help()),
            InlineKeyboardButton.WithCallbackData("🔌 Отвязать аккаунт", BotCallbackData.UnlinkAsk())
        ]
    ]);

    private static InlineKeyboardMarkup BuildQuickNavigationKeyboard() => new(
    [
        [
            InlineKeyboardButton.WithCallbackData("📂 Мои проекты", BotCallbackData.Projects(1)),
            InlineKeyboardButton.WithCallbackData("❓ Помощь", BotCallbackData.Help())
        ]
    ]);

    private static InlineKeyboardMarkup BuildMenuOnlyKeyboard() => new(
    [
        [InlineKeyboardButton.WithCallbackData("🏠 Главное меню", BotCallbackData.Menu())]
    ]);

    private static InlineKeyboardMarkup BuildBackToProjectsKeyboard() => new(
    [
        [InlineKeyboardButton.WithCallbackData("📂 К проектам", BotCallbackData.Projects(1))]
    ]);

    private static InlineKeyboardMarkup BuildBackToProjectKeyboard(int projectId) => new(
    [
        [InlineKeyboardButton.WithCallbackData("⬅️ К проекту", BotCallbackData.Project(projectId))]
    ]);

    private static InlineKeyboardMarkup BuildAnalysisCardKeyboard(int projectId, int analysisId) => new(
    [
        [
            InlineKeyboardButton.WithCallbackData(
                "🔄 Обновить",
                analysisId > 0 ? BotCallbackData.Analysis(projectId, analysisId) : BotCallbackData.Latest(projectId)),
            InlineKeyboardButton.WithCallbackData("▶️ Запустить заново", BotCallbackData.RunAnalysis(projectId))
        ],
        [
            InlineKeyboardButton.WithCallbackData("📋 История", BotCallbackData.Analyses(projectId, 1)),
            InlineKeyboardButton.WithCallbackData("⬅️ К проекту", BotCallbackData.Project(projectId))
        ]
    ]);

    private static InlineKeyboardMarkup BuildQueuedAnalysisKeyboard(int projectId, int analysisId) => new(
    [
        [InlineKeyboardButton.WithCallbackData("🔄 Проверить статус", BotCallbackData.Analysis(projectId, analysisId))],
        [InlineKeyboardButton.WithCallbackData("⬅️ К проекту", BotCallbackData.Project(projectId))]
    ]);

    private static InlineKeyboardMarkup BuildUnlinkConfirmKeyboard() => new(
    [
        [
            InlineKeyboardButton.WithCallbackData("✅ Да, отвязать", BotCallbackData.UnlinkConfirm()),
            InlineKeyboardButton.WithCallbackData("❌ Отмена", BotCallbackData.UnlinkCancel())
        ]
    ]);

    private static string FormatAnalysisCard(string title, AnalysisDto analysis)
    {
        var results = analysis.Results ?? [];
        var critical = results.Count(r => r.Severity == Severity.Critical);
        var error = results.Count(r => r.Severity == Severity.Error);
        var warning = results.Count(r => r.Severity == Severity.Warning);
        var info = results.Count(r => r.Severity == Severity.Info);
        var emoji = GetStatusEmoji(analysis.Status);

        var sb = new StringBuilder();
        sb.AppendLine($"{emoji} {title}");
        sb.AppendLine($"ID: #{analysis.Id}");
        sb.AppendLine($"Статус: {analysis.Status}");
        sb.AppendLine($"Коммит ID: {analysis.CommitId}");

        if (analysis.CompletedAt.HasValue)
        {
            sb.AppendLine($"Завершён: {analysis.CompletedAt.Value.UtcDateTime:yyyy-MM-dd HH:mm:ss 'UTC'}");
        }

        if (analysis.Status == AnalysisStatus.Completed)
        {
            sb.AppendLine($"Замечаний: {results.Count} (🔴 Critical: {critical}, 🟠 Error: {error}, 🟡 Warning: {warning}, 🔵 Info: {info})");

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

    private static string GetStatusEmoji(AnalysisStatus? status) => status switch
    {
        AnalysisStatus.Completed => "✅",
        AnalysisStatus.Pending => "⏳",
        AnalysisStatus.Running => "⚙️",
        AnalysisStatus.Failed => "❌",
        _ => "ℹ️"
    };

    private static string TruncateButtonLabel(string label, int maxLength = 48)
    {
        if (label.Length <= maxLength)
        {
            return label;
        }

        return string.Concat(label.AsSpan(0, maxLength - 1), "…");
    }

    private static string BuildHelpText() => """
        Доступные команды NetScope Bot:
        /start [токен] — приветствие или привязка аккаунта по одноразовому токену
        /menu — открыть главное меню с кнопками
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
