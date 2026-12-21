using System.Globalization;
using System.Text;

namespace NetScope.Bot.Commands;

/// <summary>
/// Типы действий интерактивной навигации через inline-кнопки Telegram.
/// </summary>
public enum BotCallbackAction
{
    Menu,
    Help,
    Dashboard,
    NotificationsOn,
    NotificationsOff,
    Projects,
    Project,
    SyncProject,
    Analyses,
    Analysis,
    Latest,
    RunAnalysis,
    Findings,
    FindingDetail,
    ExportMarkdown,
    ExportJson,
    Compare,
    CompareExportMarkdown,
    CompareExportJson,
    UnlinkAsk,
    UnlinkConfirm,
    UnlinkCancel
}

/// <summary>
/// Компактный типобезопасный протокол <c>callback_data</c> с гарантией длины до 64 байт (лимит Telegram Bot API).
/// </summary>
public sealed record BotCallbackData(
    BotCallbackAction Action,
    int ProjectId = 0,
    int AnalysisId = 0,
    int Page = 1,
    string SeverityFilter = "a",
    int FindingId = 0)
{
    /// <summary>Максимально допустимая длина callback_data в Telegram Bot API (в байтах UTF-8).</summary>
    public const int MaxTelegramCallbackBytes = 64;

    public static string Menu() => EnsureFits("menu");

    public static string Help() => EnsureFits("help");

    public static string Dashboard() => EnsureFits("dash");

    public static string NotificationsOn() => EnsureFits("notif:on");

    public static string NotificationsOff() => EnsureFits("notif:off");

    public static string Projects(int page)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(page);
        return EnsureFits(string.Create(CultureInfo.InvariantCulture, $"projs:{page}"));
    }

    public static string Project(int projectId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(projectId);
        return EnsureFits(string.Create(CultureInfo.InvariantCulture, $"proj:{projectId}"));
    }

    public static string SyncProject(int projectId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(projectId);
        return EnsureFits(string.Create(CultureInfo.InvariantCulture, $"sync:{projectId}"));
    }

    public static string Analyses(int projectId, int page)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(projectId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(page);
        return EnsureFits(string.Create(CultureInfo.InvariantCulture, $"anls:{projectId}:{page}"));
    }

    public static string Analysis(int projectId, int analysisId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(projectId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(analysisId);
        return EnsureFits(string.Create(CultureInfo.InvariantCulture, $"anl:{projectId}:{analysisId}"));
    }

    public static string Latest(int projectId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(projectId);
        return EnsureFits(string.Create(CultureInfo.InvariantCulture, $"latest:{projectId}"));
    }

    public static string RunAnalysis(int projectId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(projectId);
        return EnsureFits(string.Create(CultureInfo.InvariantCulture, $"run:{projectId}"));
    }

    public static string Findings(int projectId, int analysisId, string severityFilter = "a", int page = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(projectId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(analysisId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(page);
        if (!IsValidSeverityFilter(severityFilter))
        {
            throw new ArgumentException($"Недопустимый фильтр критичности '{severityFilter}'.", nameof(severityFilter));
        }

        return EnsureFits(string.Create(CultureInfo.InvariantCulture, $"fnd:{projectId}:{analysisId}:{severityFilter}:{page}"));
    }

    public static string FindingDetail(int projectId, int analysisId, int findingId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(projectId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(analysisId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(findingId);
        return EnsureFits(string.Create(CultureInfo.InvariantCulture, $"fndd:{projectId}:{analysisId}:{findingId}"));
    }

    public static string ExportMarkdown(int projectId, int analysisId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(projectId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(analysisId);
        return EnsureFits(string.Create(CultureInfo.InvariantCulture, $"exp:{projectId}:{analysisId}:md"));
    }

    public static string ExportJson(int projectId, int analysisId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(projectId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(analysisId);
        return EnsureFits(string.Create(CultureInfo.InvariantCulture, $"exp:{projectId}:{analysisId}:json"));
    }

    public static string Compare(int projectId, int analysisId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(projectId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(analysisId);
        return EnsureFits(string.Create(CultureInfo.InvariantCulture, $"cmp:{projectId}:{analysisId}"));
    }

    public static string CompareExportMarkdown(int projectId, int analysisId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(projectId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(analysisId);
        return EnsureFits(string.Create(CultureInfo.InvariantCulture, $"cmpmd:{projectId}:{analysisId}"));
    }

    public static string CompareExportJson(int projectId, int analysisId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(projectId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(analysisId);
        return EnsureFits(string.Create(CultureInfo.InvariantCulture, $"cmpjs:{projectId}:{analysisId}"));
    }

    public static string UnlinkAsk() => EnsureFits("unlink:ask");

    public static string UnlinkConfirm() => EnsureFits("unlink:yes");

    public static string UnlinkCancel() => EnsureFits("unlink:no");

    public static BotCallbackData? TryParse(string? rawData)
    {
        if (string.IsNullOrWhiteSpace(rawData))
        {
            return null;
        }

        var trimmed = rawData.Trim();
        if (Encoding.UTF8.GetByteCount(trimmed) > MaxTelegramCallbackBytes)
        {
            return null;
        }

        var parts = trimmed.Split(':', StringSplitOptions.None);
        return parts[0] switch
        {
            "menu" when parts.Length == 1 => new BotCallbackData(BotCallbackAction.Menu),
            "help" when parts.Length == 1 => new BotCallbackData(BotCallbackAction.Help),
            "dash" when parts.Length == 1 => new BotCallbackData(BotCallbackAction.Dashboard),
            "notif" when parts.Length == 2 && parts[1] == "on" => new BotCallbackData(BotCallbackAction.NotificationsOn),
            "notif" when parts.Length == 2 && parts[1] == "off" => new BotCallbackData(BotCallbackAction.NotificationsOff),
            "projs" when parts.Length == 2 && TryPositiveInt(parts[1], out var page)
                => new BotCallbackData(BotCallbackAction.Projects, Page: page),
            "proj" when parts.Length == 2 && TryPositiveInt(parts[1], out var projectId)
                => new BotCallbackData(BotCallbackAction.Project, ProjectId: projectId),
            "sync" when parts.Length == 2 && TryPositiveInt(parts[1], out var projectId)
                => new BotCallbackData(BotCallbackAction.SyncProject, ProjectId: projectId),
            "anls" when parts.Length == 3 && TryPositiveInt(parts[1], out var projectId) && TryPositiveInt(parts[2], out var page)
                => new BotCallbackData(BotCallbackAction.Analyses, ProjectId: projectId, Page: page),
            "anl" when parts.Length == 3 && TryPositiveInt(parts[1], out var projectId) && TryPositiveInt(parts[2], out var analysisId)
                => new BotCallbackData(BotCallbackAction.Analysis, ProjectId: projectId, AnalysisId: analysisId),
            "latest" when parts.Length == 2 && TryPositiveInt(parts[1], out var projectId)
                => new BotCallbackData(BotCallbackAction.Latest, ProjectId: projectId),
            "run" when parts.Length == 2 && TryPositiveInt(parts[1], out var projectId)
                => new BotCallbackData(BotCallbackAction.RunAnalysis, ProjectId: projectId),
            "fnd" when parts.Length == 5
                    && TryPositiveInt(parts[1], out var projectId)
                    && TryPositiveInt(parts[2], out var analysisId)
                    && IsValidSeverityFilter(parts[3])
                    && TryPositiveInt(parts[4], out var page)
                => new BotCallbackData(BotCallbackAction.Findings, ProjectId: projectId, AnalysisId: analysisId, Page: page, SeverityFilter: parts[3]),
            "fndd" when parts.Length == 4
                    && TryPositiveInt(parts[1], out var projectId)
                    && TryPositiveInt(parts[2], out var analysisId)
                    && TryPositiveInt(parts[3], out var findingId)
                => new BotCallbackData(BotCallbackAction.FindingDetail, ProjectId: projectId, AnalysisId: analysisId, FindingId: findingId),
            "exp" when parts.Length == 4
                    && TryPositiveInt(parts[1], out var projectId)
                    && TryPositiveInt(parts[2], out var analysisId)
                    && parts[3] == "md"
                => new BotCallbackData(BotCallbackAction.ExportMarkdown, ProjectId: projectId, AnalysisId: analysisId),
            "exp" when parts.Length == 4
                    && TryPositiveInt(parts[1], out var projectId)
                    && TryPositiveInt(parts[2], out var analysisId)
                    && parts[3] == "json"
                => new BotCallbackData(BotCallbackAction.ExportJson, ProjectId: projectId, AnalysisId: analysisId),
            "cmp" when parts.Length == 3
                    && TryPositiveInt(parts[1], out var projectId)
                    && TryPositiveInt(parts[2], out var analysisId)
                => new BotCallbackData(BotCallbackAction.Compare, ProjectId: projectId, AnalysisId: analysisId),
            "cmpmd" when parts.Length == 3
                    && TryPositiveInt(parts[1], out var projectId)
                    && TryPositiveInt(parts[2], out var analysisId)
                => new BotCallbackData(BotCallbackAction.CompareExportMarkdown, ProjectId: projectId, AnalysisId: analysisId),
            "cmpjs" when parts.Length == 3
                    && TryPositiveInt(parts[1], out var projectId)
                    && TryPositiveInt(parts[2], out var analysisId)
                => new BotCallbackData(BotCallbackAction.CompareExportJson, ProjectId: projectId, AnalysisId: analysisId),
            "unlink" when parts.Length == 2 && parts[1] == "ask"
                => new BotCallbackData(BotCallbackAction.UnlinkAsk),
            "unlink" when parts.Length == 2 && parts[1] == "yes"
                => new BotCallbackData(BotCallbackAction.UnlinkConfirm),
            "unlink" when parts.Length == 2 && parts[1] == "no"
                => new BotCallbackData(BotCallbackAction.UnlinkCancel),
            _ => null
        };
    }

    private static bool IsValidSeverityFilter(string? filter) =>
        filter is "a" or "c" or "e" or "w" or "i";

    private static bool TryPositiveInt(string value, out int result) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out result) && result > 0;

    private static string EnsureFits(string value)
    {
        var byteCount = Encoding.UTF8.GetByteCount(value);
        if (byteCount > MaxTelegramCallbackBytes)
        {
            throw new InvalidOperationException(
                $"Длина callback_data '{value}' ({byteCount} байт) превышает лимит Telegram ({MaxTelegramCallbackBytes} байт).");
        }

        return value;
    }
}
