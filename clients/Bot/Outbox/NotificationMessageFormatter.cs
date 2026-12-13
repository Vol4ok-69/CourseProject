using System.Globalization;
using System.Text;
using NetScope.Bot.Api.Contracts;

namespace NetScope.Bot.Outbox;

/// <summary>
/// Формирует понятные текстовые сообщения для Telegram по разобранным уведомлениям Outbox.
/// </summary>
public static class NotificationMessageFormatter
{
    public static string Format(ParsedBotNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var sb = new StringBuilder();

        if (notification.NotificationType == BotNotificationType.AnalysisCompleted)
        {
            sb.AppendLine("Анализ NetScope завершён");
        }
        else
        {
            sb.AppendLine("Анализ NetScope завершился с ошибкой");
        }

        sb.AppendLine($"Проект: {notification.ProjectName} (ID {notification.ProjectId})");
        sb.AppendLine($"Анализ: #{notification.AnalysisId}");

        if (!string.IsNullOrWhiteSpace(notification.CommitHash))
        {
            var shortHash = notification.CommitHash.Length > 8 ? notification.CommitHash[..8] : notification.CommitHash;
            sb.AppendLine($"Коммит: {shortHash}");
        }

        sb.AppendLine($"Статус: {notification.Status}");

        if (notification.CompletedAt.HasValue)
        {
            sb.AppendLine($"Время: {notification.CompletedAt.Value.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture)}");
        }

        if (notification.NotificationType == BotNotificationType.AnalysisCompleted && notification.TotalFindings.HasValue)
        {
            sb.AppendLine(
                $"Замечания: {notification.TotalFindings.Value} " +
                $"(Critical: {notification.CriticalCount ?? 0}, Error: {notification.ErrorCount ?? 0}, " +
                $"Warning: {notification.WarningCount ?? 0}, Info: {notification.InfoCount ?? 0})");
        }

        if (notification.NotificationType == BotNotificationType.AnalysisFailed && !string.IsNullOrWhiteSpace(notification.ErrorMessage))
        {
            sb.AppendLine($"Причина: {notification.ErrorMessage}");
        }

        return sb.ToString().TrimEnd();
    }
}
