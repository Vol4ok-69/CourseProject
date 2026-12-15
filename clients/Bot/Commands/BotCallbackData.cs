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
    Projects,
    Project,
    Analyses,
    Analysis,
    Latest,
    RunAnalysis,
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
    int Page = 1)
{
    /// <summary>Максимально допустимая длина callback_data в Telegram Bot API (в байтах UTF-8).</summary>
    public const int MaxTelegramCallbackBytes = 64;

    public static string Menu() => EnsureFits("menu");

    public static string Help() => EnsureFits("help");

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
            "projs" when parts.Length == 2 && TryPositiveInt(parts[1], out var page)
                => new BotCallbackData(BotCallbackAction.Projects, Page: page),
            "proj" when parts.Length == 2 && TryPositiveInt(parts[1], out var projectId)
                => new BotCallbackData(BotCallbackAction.Project, ProjectId: projectId),
            "anls" when parts.Length == 3 && TryPositiveInt(parts[1], out var projectId) && TryPositiveInt(parts[2], out var page)
                => new BotCallbackData(BotCallbackAction.Analyses, ProjectId: projectId, Page: page),
            "anl" when parts.Length == 3 && TryPositiveInt(parts[1], out var projectId) && TryPositiveInt(parts[2], out var analysisId)
                => new BotCallbackData(BotCallbackAction.Analysis, ProjectId: projectId, AnalysisId: analysisId),
            "latest" when parts.Length == 2 && TryPositiveInt(parts[1], out var projectId)
                => new BotCallbackData(BotCallbackAction.Latest, ProjectId: projectId),
            "run" when parts.Length == 2 && TryPositiveInt(parts[1], out var projectId)
                => new BotCallbackData(BotCallbackAction.RunAnalysis, ProjectId: projectId),
            "unlink" when parts.Length == 2 && parts[1] == "ask"
                => new BotCallbackData(BotCallbackAction.UnlinkAsk),
            "unlink" when parts.Length == 2 && parts[1] == "yes"
                => new BotCallbackData(BotCallbackAction.UnlinkConfirm),
            "unlink" when parts.Length == 2 && parts[1] == "no"
                => new BotCallbackData(BotCallbackAction.UnlinkCancel),
            _ => null
        };
    }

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
