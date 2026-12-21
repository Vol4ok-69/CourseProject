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
    private const int FindingsPageSize = 5;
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
            "/menu" => await BuildMainMenuResponseAsync(botUserId, cancellationToken),
            "/dashboard" => await HandleDashboardAsync(botUserId, cancellationToken),
            "/help" => BuildHelpResponse(),
            "/projects" => await HandleProjectsCommandAsync(botUserId, command.Args, cancellationToken),
            "/project" => await HandleProjectCommandAsync(botUserId, command.Args, cancellationToken),
            "/sync" => await HandleSyncCommandAsync(botUserId, command.Args, cancellationToken),
            "/analyses" => await HandleAnalysesCommandAsync(botUserId, command.Args, cancellationToken),
            "/analysis" => await HandleAnalysisByIdCommandAsync(botUserId, command.Args, cancellationToken),
            "/compare" => await HandleCompareCommandAsync(botUserId, command.Args, cancellationToken),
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
            BotCallbackAction.Menu => await BuildMainMenuResponseAsync(botUserId, cancellationToken),
            BotCallbackAction.Help => BuildHelpResponse(),
            BotCallbackAction.Dashboard => await HandleDashboardAsync(botUserId, cancellationToken),
            BotCallbackAction.NotificationsOn => await HandleToggleNotificationsAsync(botUserId, true, cancellationToken),
            BotCallbackAction.NotificationsOff => await HandleToggleNotificationsAsync(botUserId, false, cancellationToken),
            BotCallbackAction.Projects => await HandleProjectsPageAsync(botUserId, parsed.Page, InteractiveProjectsPageSize, cancellationToken),
            BotCallbackAction.Project => await HandleProjectByIdAsync(botUserId, parsed.ProjectId, cancellationToken),
            BotCallbackAction.SyncProject => await HandleSyncByProjectIdAsync(botUserId, parsed.ProjectId, cancellationToken),
            BotCallbackAction.Analyses => await HandleAnalysesPageAsync(botUserId, parsed.ProjectId, parsed.Page, InteractiveAnalysesPageSize, cancellationToken),
            BotCallbackAction.Analysis => await HandleAnalysisCardAsync(botUserId, parsed.ProjectId, parsed.AnalysisId, cancellationToken),
            BotCallbackAction.Latest => await HandleLatestByProjectIdAsync(botUserId, parsed.ProjectId, cancellationToken),
            BotCallbackAction.RunAnalysis => await HandleRunAnalysisByProjectIdAsync(botUserId, parsed.ProjectId, cancellationToken),
            BotCallbackAction.Findings => await HandleFindingsPageAsync(botUserId, parsed.ProjectId, parsed.AnalysisId, parsed.SeverityFilter, parsed.Page, cancellationToken),
            BotCallbackAction.FindingDetail => await HandleFindingDetailAsync(botUserId, parsed.ProjectId, parsed.AnalysisId, parsed.FindingId, cancellationToken),
            BotCallbackAction.ExportMarkdown => await HandleExportAsync(botUserId, parsed.ProjectId, parsed.AnalysisId, asJson: false, cancellationToken),
            BotCallbackAction.ExportJson => await HandleExportAsync(botUserId, parsed.ProjectId, parsed.AnalysisId, asJson: true, cancellationToken),
            BotCallbackAction.Compare => await HandleCompareCallbackAsync(botUserId, parsed.ProjectId, parsed.AnalysisId, cancellationToken),
            BotCallbackAction.CompareExportMarkdown => await HandleCompareExportAsync(botUserId, parsed.ProjectId, parsed.AnalysisId, asJson: false, cancellationToken),
            BotCallbackAction.CompareExportJson => await HandleCompareExportAsync(botUserId, parsed.ProjectId, parsed.AnalysisId, asJson: true, cancellationToken),
            BotCallbackAction.UnlinkAsk => new BotResponse(
                "Вы уверены, что хотите отвязать Telegram-аккаунт от NetScope? Все ожидающие уведомления будут отменены.",
                BuildUnlinkConfirmKeyboard()),
            BotCallbackAction.UnlinkConfirm => await HandleUnlinkAsync(botUserId, cancellationToken, toast: "Аккаунт отвязан"),
            BotCallbackAction.UnlinkCancel => await BuildMainMenuResponseAsync(botUserId, cancellationToken, toast: "Отвязка отменена"),
            _ => await BuildMainMenuResponseAsync(botUserId, cancellationToken)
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
                ? BuildAnalysisCardKeyboard(numericProjectId, analysisId, result.Value!)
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
            BuildAnalysisCardKeyboard(projectId, analysisId, result.Value!));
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
                ? BuildAnalysisCardKeyboard(numericProjectId, analysis.Id ?? 0, analysis)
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
            BuildAnalysisCardKeyboard(projectId, analysis.Id ?? 0, analysis));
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
            ? BuildAnalysisCardKeyboard(numericProjectId, analysis.Id.Value, analysis)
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

    private async Task<BotResponse> HandleDashboardAsync(
        long botUserId,
        CancellationToken cancellationToken)
    {
        var result = await _backendClient.GetDashboardOverviewAsync(botUserId, cancellationToken);
        if (!result.IsSuccess)
        {
            return new BotResponse(FormatApiError(result.Error!), BuildMenuOnlyKeyboard());
        }

        var overview = result.Value!;
        var summary = overview.Summary ?? new DashboardSummaryDto();
        var sb = new StringBuilder();
        sb.AppendLine("📊 Сводка NetScope");
        sb.AppendLine($"📁 Проектов: {summary.ProjectsCount ?? 0}");
        sb.AppendLine($"🔎 Анализов: {summary.AnalysesCount ?? 0} (активных: {summary.ActiveAnalysesCount ?? 0})");
        sb.AppendLine(
            $"⚠️ Замечаний: {summary.TotalFindingsCount ?? 0} " +
            $"(🔴 Critical: {summary.CriticalCount ?? 0}, 🟠 Error: {summary.ErrorCount ?? 0}, " +
            $"🟡 Warning: {summary.WarningCount ?? 0}, 🔵 Info: {summary.InfoCount ?? 0})");

        var rows = new List<InlineKeyboardButton[]>();
        var recentProjects = (overview.RecentProjects ?? []).Where(p => p.Id is > 0).Take(4).ToList();
        foreach (var proj in recentProjects)
        {
            var label = TruncateButtonLabel($"📁 {proj.Name ?? $"Проект #{proj.Id}"}");
            rows.Add([InlineKeyboardButton.WithCallbackData(label, BotCallbackData.Project(proj.Id!.Value))]);
        }

        rows.Add(
        [
            InlineKeyboardButton.WithCallbackData("📂 Все проекты", BotCallbackData.Projects(1)),
            InlineKeyboardButton.WithCallbackData("🏠 Меню", BotCallbackData.Menu())
        ]);

        return new BotResponse(sb.ToString().TrimEnd(), new InlineKeyboardMarkup(rows));
    }

    private async Task<BotResponse> HandleToggleNotificationsAsync(
        long botUserId,
        bool isEnabled,
        CancellationToken cancellationToken)
    {
        var result = await _backendClient.UpdateNotificationsAsync(botUserId, isEnabled, cancellationToken);
        if (!result.IsSuccess)
        {
            return new BotResponse(
                FormatApiError(result.Error!),
                BuildMenuOnlyKeyboard(),
                CallbackToast: "Не удалось обновить уведомления");
        }

        var toast = isEnabled ? "Уведомления включены" : "Уведомления отключены";
        return BuildMainMenuResponse(result.Value?.IsNotificationsEnabled, toast);
    }

    private async Task<BotResponse> HandleSyncCommandAsync(
        long botUserId,
        string[] args,
        CancellationToken cancellationToken)
    {
        if (args.Length < 1)
        {
            return new BotResponse("Использование: /sync <ID или имя проекта>", BuildMenuOnlyKeyboard());
        }

        var selector = string.Join(' ', args);
        var result = await _backendClient.SyncProjectAsync(botUserId, selector, cancellationToken);
        if (!result.IsSuccess)
        {
            return new BotResponse(FormatApiError(result.Error!), BuildBackToProjectsKeyboard());
        }

        var sync = result.Value!;
        var numericProjectId = int.TryParse(selector, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedPid) && parsedPid > 0
            ? parsedPid
            : 0;

        var text = FormatSyncResult(selector, sync);
        var markup = numericProjectId > 0
            ? BuildSyncResultKeyboard(numericProjectId)
            : BuildBackToProjectsKeyboard();

        return new BotResponse(text, markup);
    }

    private async Task<BotResponse> HandleSyncByProjectIdAsync(
        long botUserId,
        int projectId,
        CancellationToken cancellationToken)
    {
        var selector = projectId.ToString(CultureInfo.InvariantCulture);
        var result = await _backendClient.SyncProjectAsync(botUserId, selector, cancellationToken);
        if (!result.IsSuccess)
        {
            return new BotResponse(
                FormatApiError(result.Error!),
                BuildBackToProjectKeyboard(projectId),
                CallbackToast: "Ошибка синхронизации");
        }

        return new BotResponse(
            FormatSyncResult($"#{projectId}", result.Value!),
            BuildSyncResultKeyboard(projectId),
            CallbackToast: "Синхронизация завершена");
    }

    private async Task<BotResponse> HandleFindingsPageAsync(
        long botUserId,
        int projectId,
        int analysisId,
        string severityFilter,
        int page,
        CancellationToken cancellationToken)
    {
        var selector = projectId.ToString(CultureInfo.InvariantCulture);
        var result = await _backendClient.GetProjectAnalysisByIdAsync(botUserId, selector, analysisId, cancellationToken);
        if (!result.IsSuccess)
        {
            return new BotResponse(FormatApiError(result.Error!), BuildBackToProjectKeyboard(projectId));
        }

        var allResults = result.Value!.Results?.ToList() ?? [];
        var criticalCount = allResults.Count(r => r.Severity == Severity.Critical);
        var errorCount = allResults.Count(r => r.Severity == Severity.Error);
        var warningCount = allResults.Count(r => r.Severity == Severity.Warning);
        var infoCount = allResults.Count(r => r.Severity == Severity.Info);

        var filtered = severityFilter switch
        {
            "c" => allResults.Where(r => r.Severity == Severity.Critical).ToList(),
            "e" => allResults.Where(r => r.Severity == Severity.Error).ToList(),
            "w" => allResults.Where(r => r.Severity == Severity.Warning).ToList(),
            "i" => allResults.Where(r => r.Severity == Severity.Info).ToList(),
            _ => allResults
        };

        var totalPages = Math.Max(1, (int)Math.Ceiling((double)filtered.Count / FindingsPageSize));
        var currentPage = Math.Clamp(page, 1, totalPages);
        var pageItems = filtered.Skip((currentPage - 1) * FindingsPageSize).Take(FindingsPageSize).ToList();

        var sb = new StringBuilder();
        sb.AppendLine($"🔎 Замечания анализа #{analysisId} (фильтр: {GetSeverityFilterTitle(severityFilter)})");
        sb.AppendLine($"Найдено: {filtered.Count} | стр. {currentPage} из {totalPages}");

        if (pageItems.Count == 0)
        {
            sb.AppendLine("Замечания для выбранного фильтра отсутствуют.");
        }
        else
        {
            foreach (var item in pageItems)
            {
                var emoji = GetSeverityEmoji(item.Severity);
                var shortFile = ShortenFilePath(item.FilePath);
                sb.AppendLine($"• {emoji} {item.Rule} — {shortFile}:{item.LineNumber ?? 0}");
            }
        }

        var rows = new List<InlineKeyboardButton[]>
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData(
                    severityFilter == "a" ? $"• Все ({allResults.Count})" : $"Все ({allResults.Count})",
                    BotCallbackData.Findings(projectId, analysisId, "a", 1)),
                InlineKeyboardButton.WithCallbackData(
                    severityFilter == "c" ? $"• 🔴 {criticalCount}" : $"🔴 {criticalCount}",
                    BotCallbackData.Findings(projectId, analysisId, "c", 1)),
                InlineKeyboardButton.WithCallbackData(
                    severityFilter == "e" ? $"• 🟠 {errorCount}" : $"🟠 {errorCount}",
                    BotCallbackData.Findings(projectId, analysisId, "e", 1)),
                InlineKeyboardButton.WithCallbackData(
                    severityFilter == "w" ? $"• 🟡 {warningCount}" : $"🟡 {warningCount}",
                    BotCallbackData.Findings(projectId, analysisId, "w", 1)),
                InlineKeyboardButton.WithCallbackData(
                    severityFilter == "i" ? $"• 🔵 {infoCount}" : $"🔵 {infoCount}",
                    BotCallbackData.Findings(projectId, analysisId, "i", 1))
            }
        };

        foreach (var item in pageItems)
        {
            if (item.Id is > 0)
            {
                var emoji = GetSeverityEmoji(item.Severity);
                var shortFile = ShortenFilePath(item.FilePath, 22);
                var label = TruncateButtonLabel($"{emoji} {item.Rule} • {shortFile}:{item.LineNumber ?? 0}");
                rows.Add([InlineKeyboardButton.WithCallbackData(label, BotCallbackData.FindingDetail(projectId, analysisId, item.Id.Value))]);
            }
        }

        var navRow = new List<InlineKeyboardButton>();
        if (currentPage > 1)
        {
            navRow.Add(InlineKeyboardButton.WithCallbackData("⬅️ Назад", BotCallbackData.Findings(projectId, analysisId, severityFilter, currentPage - 1)));
        }
        if (currentPage < totalPages)
        {
            navRow.Add(InlineKeyboardButton.WithCallbackData("Вперёд ➡️", BotCallbackData.Findings(projectId, analysisId, severityFilter, currentPage + 1)));
        }
        if (navRow.Count > 0)
        {
            rows.Add([.. navRow]);
        }

        rows.Add([InlineKeyboardButton.WithCallbackData("⬅️ К анализу", BotCallbackData.Analysis(projectId, analysisId))]);
        return new BotResponse(sb.ToString().TrimEnd(), new InlineKeyboardMarkup(rows));
    }

    private async Task<BotResponse> HandleFindingDetailAsync(
        long botUserId,
        int projectId,
        int analysisId,
        int findingId,
        CancellationToken cancellationToken)
    {
        var selector = projectId.ToString(CultureInfo.InvariantCulture);
        var result = await _backendClient.GetProjectAnalysisByIdAsync(botUserId, selector, analysisId, cancellationToken);
        if (!result.IsSuccess)
        {
            return new BotResponse(FormatApiError(result.Error!), BuildBackToProjectKeyboard(projectId));
        }

        var finding = (result.Value!.Results ?? []).FirstOrDefault(r => r.Id == findingId);
        if (finding is null)
        {
            return new BotResponse(
                $"Замечание #{findingId} не найдено в анализе #{analysisId}.",
                new InlineKeyboardMarkup([
                    [InlineKeyboardButton.WithCallbackData("⬅️ К замечаниям", BotCallbackData.Findings(projectId, analysisId, "a", 1))],
                    [InlineKeyboardButton.WithCallbackData("⬅️ К анализу", BotCallbackData.Analysis(projectId, analysisId))]
                ]));
        }

        var emoji = GetSeverityEmoji(finding.Severity);
        var location = finding.ColumnNumber.HasValue
            ? $"{finding.FilePath}:{finding.LineNumber ?? 0}:{finding.ColumnNumber.Value}"
            : $"{finding.FilePath}:{finding.LineNumber ?? 0}";

        var sb = new StringBuilder();
        sb.AppendLine($"{emoji} Замечание #{finding.Id}");
        sb.AppendLine($"Критичность: {finding.Severity}");
        sb.AppendLine($"Правило: {finding.Rule}");
        if (!string.IsNullOrWhiteSpace(finding.DiagnosticCode))
        {
            sb.AppendLine($"Код диагностики: {finding.DiagnosticCode}");
        }
        sb.AppendLine($"Анализатор: {finding.AnalyzerType}");
        sb.AppendLine($"Расположение: {location}");
        sb.AppendLine($"Сообщение: {finding.Message}");
        if (!string.IsNullOrWhiteSpace(finding.Recommendation))
        {
            sb.AppendLine($"Рекомендация: {finding.Recommendation}");
        }

        var markup = new InlineKeyboardMarkup(
        [
            [InlineKeyboardButton.WithCallbackData("⬅️ К замечаниям", BotCallbackData.Findings(projectId, analysisId, "a", 1))],
            [InlineKeyboardButton.WithCallbackData("⬅️ К анализу", BotCallbackData.Analysis(projectId, analysisId))]
        ]);

        return new BotResponse(sb.ToString().TrimEnd(), markup);
    }

    private async Task<BotResponse> HandleExportAsync(
        long botUserId,
        int projectId,
        int analysisId,
        bool asJson,
        CancellationToken cancellationToken)
    {
        var selector = projectId.ToString(CultureInfo.InvariantCulture);
        var result = await _backendClient.GetProjectAnalysisByIdAsync(botUserId, selector, analysisId, cancellationToken);
        if (!result.IsSuccess)
        {
            return new BotResponse(
                FormatApiError(result.Error!),
                BuildBackToProjectKeyboard(projectId),
                CallbackToast: "Не удалось выгрузить отчёт");
        }

        var analysis = result.Value!;
        var content = asJson
            ? BotReportExporter.BuildJson(analysis)
            : BotReportExporter.BuildMarkdown(projectId, analysis);
        var ext = asJson ? "json" : "md";

        return new BotResponse(
            Text: string.Empty,
            CallbackToast: "Отчёт отправлен",
            EditExistingMessage: false,
            Document: new BotFileAttachment(
                $"netscope-analysis-{analysisId}.{ext}",
                content,
                $"📎 Отчёт по анализу #{analysisId} ({ext.ToUpperInvariant()})"));
    }

    private async Task<BotResponse> HandleCompareCommandAsync(
        long botUserId,
        string[] args,
        CancellationToken cancellationToken)
    {
        if (args.Length is < 2 or > 3)
        {
            return new BotResponse(
                "Использование: /compare <ID или имя> <targetAnalysisId> или /compare <ID или имя> <baseAnalysisId> <targetAnalysisId>",
                BuildBackToProjectsKeyboard());
        }

        var selector = args[0];
        int? baseAnalysisId = null;
        int targetAnalysisId;

        if (args.Length == 2)
        {
            if (!int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out targetAnalysisId) || targetAnalysisId <= 0)
            {
                return new BotResponse("ID целевого анализа должен быть положительным целым числом.", BuildBackToProjectsKeyboard());
            }
        }
        else
        {
            if (!int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var parsedBase) || parsedBase <= 0 ||
                !int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out targetAnalysisId) || targetAnalysisId <= 0)
            {
                return new BotResponse("ID базового и целевого анализов должны быть положительными целыми числами.", BuildBackToProjectsKeyboard());
            }

            if (parsedBase == targetAnalysisId)
            {
                return new BotResponse("Нельзя сравнивать анализ сам с собой.", BuildBackToProjectsKeyboard());
            }

            baseAnalysisId = parsedBase;
        }

        var result = await _backendClient.CompareProjectAnalysesAsync(
            botUserId,
            selector,
            baseAnalysisId: baseAnalysisId,
            targetAnalysisId: targetAnalysisId,
            cancellationToken: cancellationToken);

        int.TryParse(selector, NumberStyles.None, CultureInfo.InvariantCulture, out var projectId);
        if (!result.IsSuccess)
        {
            return new BotResponse(
                FormatApiError(result.Error!),
                projectId > 0 ? BuildBackToProjectKeyboard(projectId) : BuildBackToProjectsKeyboard());
        }

        return BuildComparisonResponse(projectId, result.Value!);
    }

    private async Task<BotResponse> HandleCompareCallbackAsync(
        long botUserId,
        int projectId,
        int targetAnalysisId,
        CancellationToken cancellationToken)
    {
        var selector = projectId.ToString(CultureInfo.InvariantCulture);
        var result = await _backendClient.CompareProjectAnalysesAsync(
            botUserId,
            selector,
            targetAnalysisId: targetAnalysisId,
            cancellationToken: cancellationToken);

        if (!result.IsSuccess)
        {
            return new BotResponse(
                FormatApiError(result.Error!),
                BuildBackToProjectKeyboard(projectId),
                CallbackToast: "Сравнение недоступно");
        }

        return BuildComparisonResponse(projectId, result.Value!);
    }

    private async Task<BotResponse> HandleCompareExportAsync(
        long botUserId,
        int projectId,
        int targetAnalysisId,
        bool asJson,
        CancellationToken cancellationToken)
    {
        var selector = projectId.ToString(CultureInfo.InvariantCulture);
        var result = await _backendClient.CompareProjectAnalysesAsync(
            botUserId,
            selector,
            targetAnalysisId: targetAnalysisId,
            cancellationToken: cancellationToken);

        if (!result.IsSuccess)
        {
            return new BotResponse(
                FormatApiError(result.Error!),
                BuildBackToProjectKeyboard(projectId),
                CallbackToast: "Не удалось выгрузить сравнение");
        }

        var comparison = result.Value!;
        var content = asJson
            ? BotReportExporter.BuildComparisonJson(comparison)
            : BotReportExporter.BuildComparisonMarkdown(projectId, comparison);
        var ext = asJson ? "json" : "md";

        return new BotResponse(
            Text: string.Empty,
            CallbackToast: "Отчёт сравнения отправлен",
            EditExistingMessage: false,
            Document: new BotFileAttachment(
                $"netscope-compare-{comparison.BaseAnalysis?.Id ?? 0}-{targetAnalysisId}.{ext}",
                content,
                $"⚖️ Сравнение анализов #{comparison.BaseAnalysis?.Id} → #{targetAnalysisId} ({ext.ToUpperInvariant()})"));
    }

    private static BotResponse BuildComparisonResponse(int projectId, AnalysisComparisonDto comparison)
    {
        var baseEp = comparison.BaseAnalysis;
        var targetEp = comparison.TargetAnalysis;
        var summary = comparison.Summary;
        var delta = summary?.NetDelta ?? 0;
        var deltaText = delta > 0 ? $"+{delta}" : delta.ToString(CultureInfo.InvariantCulture);

        var sb = new StringBuilder();
        sb.AppendLine($"⚖️ Сравнение анализов: #{baseEp?.Id} → #{targetEp?.Id}");
        sb.AppendLine($"Базовый: #{baseEp?.Id} ({ShortenCommitHash(baseEp?.CommitHash)}) — {baseEp?.FindingsCount ?? 0} зам.");
        sb.AppendLine($"Целевой: #{targetEp?.Id} ({ShortenCommitHash(targetEp?.CommitHash)}) — {targetEp?.FindingsCount ?? 0} зам.");
        sb.AppendLine();
        sb.AppendLine($"+Новых: {summary?.AddedCount ?? 0} | -Исправленных: {summary?.ResolvedCount ?? 0} | =Оставшихся: {summary?.UnchangedCount ?? 0}");
        sb.AppendLine($"Дельта: {deltaText}");
        sb.AppendLine($"Новые по критичности: C:{summary?.AddedBySeverity?.Critical ?? 0} E:{summary?.AddedBySeverity?.Error ?? 0} W:{summary?.AddedBySeverity?.Warning ?? 0} I:{summary?.AddedBySeverity?.Info ?? 0}");

        var topNew = (comparison.Added ?? [])
            .Where(f => f.Severity is Severity.Critical or Severity.Error)
            .Take(5)
            .ToList();

        if (topNew.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Топ новых Critical/Error:");
            foreach (var item in topNew)
            {
                var line = $"• [{item.Severity}] {item.Rule} — {item.FilePath}:{item.LineNumber ?? 0}";
                if (sb.Length + line.Length + 2 > 3800)
                {
                    break;
                }

                sb.AppendLine(line);
            }
        }

        var targetId = targetEp?.Id ?? 0;
        InlineKeyboardMarkup? keyboard = null;
        if (projectId > 0 && targetId > 0)
        {
            keyboard = new InlineKeyboardMarkup(
            [
                [
                    InlineKeyboardButton.WithCallbackData("📄 Отчёт MD", BotCallbackData.CompareExportMarkdown(projectId, targetId)),
                    InlineKeyboardButton.WithCallbackData("📦 Отчёт JSON", BotCallbackData.CompareExportJson(projectId, targetId))
                ],
                [
                    InlineKeyboardButton.WithCallbackData("⬅️ К анализу", BotCallbackData.Analysis(projectId, targetId)),
                    InlineKeyboardButton.WithCallbackData("📁 К проекту", BotCallbackData.Project(projectId))
                ]
            ]);
        }

        return new BotResponse(sb.ToString().TrimEnd(), keyboard);
    }

    private async Task<BotResponse> BuildMainMenuResponseAsync(
        long botUserId,
        CancellationToken cancellationToken,
        string? toast = null)
    {
        bool? notificationsEnabled = null;
        try
        {
            var status = await _backendClient.GetAccountStatusAsync(botUserId, cancellationToken);
            if (status.IsSuccess && status.Value is { IsLinked: true })
            {
                notificationsEnabled = status.Value.IsNotificationsEnabled;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // При недоступности статуса главное меню открывается без тумблера.
        }

        return BuildMainMenuResponse(notificationsEnabled, toast);
    }

    private static BotResponse BuildMainMenuResponse(bool? notificationsEnabled = null, string? toast = null) => new(
        "🏠 Главное меню NetScope Bot\n\nВыберите раздел ниже или используйте текстовые команды (/help).",
        BuildMainMenuKeyboard(notificationsEnabled),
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
                InlineKeyboardButton.WithCallbackData("🔄 Синхронизировать", BotCallbackData.SyncProject(pid))
            ],
            [
                InlineKeyboardButton.WithCallbackData("📊 Последний анализ", BotCallbackData.Latest(pid)),
                InlineKeyboardButton.WithCallbackData("📋 История анализов", BotCallbackData.Analyses(pid, 1))
            ],
            [
                InlineKeyboardButton.WithCallbackData("⬅️ К проектам", BotCallbackData.Projects(1))
            ]
        ]);

        return new BotResponse(text, markup);
    }

    private static InlineKeyboardMarkup BuildMainMenuKeyboard(bool? notificationsEnabled = null)
    {
        var rows = new List<InlineKeyboardButton[]>
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("📊 Сводка", BotCallbackData.Dashboard()),
                InlineKeyboardButton.WithCallbackData("📂 Мои проекты", BotCallbackData.Projects(1))
            }
        };

        if (notificationsEnabled.HasValue)
        {
            var isEnabled = notificationsEnabled.Value;
            var toggleLabel = isEnabled ? "🔔 Уведомления: ВКЛ" : "🔕 Уведомления: ВЫКЛ";
            var toggleData = isEnabled ? BotCallbackData.NotificationsOff() : BotCallbackData.NotificationsOn();
            rows.Add([InlineKeyboardButton.WithCallbackData(toggleLabel, toggleData)]);
        }

        rows.Add(
        [
            InlineKeyboardButton.WithCallbackData("❓ Помощь", BotCallbackData.Help()),
            InlineKeyboardButton.WithCallbackData("🔌 Отвязать", BotCallbackData.UnlinkAsk())
        ]);

        return new InlineKeyboardMarkup(rows);
    }

    private static InlineKeyboardMarkup BuildSyncResultKeyboard(int projectId) => new(
    [
        [
            InlineKeyboardButton.WithCallbackData("▶️ Запустить анализ", BotCallbackData.RunAnalysis(projectId)),
            InlineKeyboardButton.WithCallbackData("⬅️ К проекту", BotCallbackData.Project(projectId))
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

    private static InlineKeyboardMarkup BuildAnalysisCardKeyboard(int projectId, int analysisId, AnalysisDto? analysis = null)
    {
        var rows = new List<InlineKeyboardButton[]>();
        var resultsCount = analysis?.Results?.Count ?? 0;

        if (analysis?.Status == AnalysisStatus.Completed && analysisId > 0)
        {
            if (resultsCount > 0)
            {
                rows.Add([InlineKeyboardButton.WithCallbackData($"🔎 Все замечания ({resultsCount})", BotCallbackData.Findings(projectId, analysisId, "a", 1))]);
                rows.Add(
                [
                    InlineKeyboardButton.WithCallbackData("📎 Отчёт MD", BotCallbackData.ExportMarkdown(projectId, analysisId)),
                    InlineKeyboardButton.WithCallbackData("📎 Отчёт JSON", BotCallbackData.ExportJson(projectId, analysisId))
                ]);
            }

            rows.Add([InlineKeyboardButton.WithCallbackData("⚖️ Сравнить с предыдущим", BotCallbackData.Compare(projectId, analysisId))]);
        }

        rows.Add(
        [
            InlineKeyboardButton.WithCallbackData(
                "🔄 Обновить",
                analysisId > 0 ? BotCallbackData.Analysis(projectId, analysisId) : BotCallbackData.Latest(projectId)),
            InlineKeyboardButton.WithCallbackData("▶️ Запустить заново", BotCallbackData.RunAnalysis(projectId))
        ]);

        rows.Add(
        [
            InlineKeyboardButton.WithCallbackData("📋 История", BotCallbackData.Analyses(projectId, 1)),
            InlineKeyboardButton.WithCallbackData("⬅️ К проекту", BotCallbackData.Project(projectId))
        ]);

        return new InlineKeyboardMarkup(rows);
    }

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

    private static string FormatSyncResult(string projectLabel, GitHubSyncResultDto sync)
    {
        var statusNote = sync.AlreadyCurrent == true
            ? "Репозиторий уже актуален."
            : "Новые коммиты сохранены.";

        return $"🔄 Синхронизация проекта {projectLabel} завершена.\n" +
               $"{statusNote}\n" +
               $"Добавлено коммитов: {sync.Added ?? 0}\n" +
               $"Пропущено: {sync.Skipped ?? 0}";
    }

    private static string GetSeverityEmoji(Severity? severity) => severity switch
    {
        Severity.Critical => "🔴",
        Severity.Error => "🟠",
        Severity.Warning => "🟡",
        Severity.Info => "🔵",
        _ => "ℹ️"
    };

    private static string GetSeverityFilterTitle(string filter) => filter switch
    {
        "c" => "Critical",
        "e" => "Error",
        "w" => "Warning",
        "i" => "Info",
        _ => "Все"
    };

    private static string ShortenFilePath(string? filePath, int maxLength = 36)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return "(без файла)";
        }

        var normalized = filePath.Replace('\\', '/');
        if (normalized.Length <= maxLength)
        {
            return normalized;
        }

        return string.Concat("…", normalized.AsSpan(normalized.Length - (maxLength - 1)));
    }

    private static string BuildHelpText() => """
        Доступные команды NetScope Bot:
        /start [токен] — приветствие или привязка аккаунта по одноразовому токену
        /menu — открыть главное меню с кнопками
        /dashboard — сводка по проектам, анализам и замечаниям
        /help — показать эту справку
        /projects [страница] — список ваших проектов
        /project <ID или имя> — сведения о проекте
        /sync <ID или имя> — синхронизировать коммиты проекта с GitHub
        /analyses <ID или имя> [страница] — история анализов проекта
        /analysis <ID или имя> <ID анализа> — подробности анализа по ID
        /compare <ID или имя> [baseId] <targetId> — сравнить завершённые анализы проекта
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
        "ANALYSIS_NOT_COMPLETED" => "Один или оба сравниваемых анализа ещё не завершены.",
        "ANALYSIS_ALREADY_QUEUED" => "Анализ для этого коммита уже находится в очереди или выполняется.",
        "GITHUB_TOKEN_REQUIRED" or "GITHUB_TOKEN_EXPIRED" => "Для синхронизации подключите или обновите GitHub PAT в NetScope.",
        "GITHUB_REPO_NOT_FOUND" => "Репозиторий GitHub не найден или недоступен.",
        "SYNC_ALREADY_IN_PROGRESS" => "Синхронизация проекта уже выполняется. Повторите позже.",
        "SYNC_CHECKPOINT_CHANGED" => "История репозитория изменилась во время синхронизации. Повторите попытку.",
        "GITHUB_RATE_LIMITED" => "Превышен лимит запросов GitHub API. Попробуйте позже.",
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
