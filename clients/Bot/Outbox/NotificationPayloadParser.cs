using System.Text.Json;
using NetScope.Bot.Api.Contracts;

namespace NetScope.Bot.Outbox;

/// <summary>
/// Разобранное уведомление NetScope Outbox для формирования текста пользователю.
/// </summary>
public sealed record ParsedBotNotification(
    int NotificationId,
    BotNotificationType NotificationType,
    int SchemaVersion,
    int AnalysisId,
    int? CommitId,
    string? CommitHash,
    int ProjectId,
    string ProjectName,
    string Status,
    DateTimeOffset? CompletedAt,
    int? TotalFindings,
    int? CriticalCount,
    int? ErrorCount,
    int? WarningCount,
    int? InfoCount,
    string? ErrorMessage);

/// <summary>
/// Результат разбора полезной нагрузки уведомления Outbox.
/// </summary>
public sealed record NotificationParseResult(
    bool IsSuccess,
    ParsedBotNotification? Notification = null,
    string? ErrorReason = null);

/// <summary>
/// Разбирает версионированный JSON Payload уведомлений (<c>schemaVersion = 1</c>).
/// </summary>
public static class NotificationPayloadParser
{
    public const int SupportedSchemaVersion = 1;

    public static NotificationParseResult Parse(ClaimedBotNotificationDto item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (!item.Id.HasValue || item.Id.Value <= 0)
        {
            return new NotificationParseResult(false, ErrorReason: "Отсутствует корректный идентификатор уведомления.");
        }

        if (!item.NotificationType.HasValue || !Enum.IsDefined(item.NotificationType.Value))
        {
            return new NotificationParseResult(false, ErrorReason: "Неизвестный тип уведомления.");
        }

        if (item.NotificationType.Value is not (BotNotificationType.AnalysisCompleted or BotNotificationType.AnalysisFailed))
        {
            return new NotificationParseResult(false, ErrorReason: $"Неподдерживаемый тип уведомления: {item.NotificationType.Value}.");
        }

        if (!TryGetJsonObject(item.Payload, out var root))
        {
            return new NotificationParseResult(false, ErrorReason: "Полезная нагрузка уведомления не является JSON-объектом.");
        }

        if (!root.TryGetProperty("schemaVersion", out var versionProp) || !versionProp.TryGetInt32(out var schemaVersion))
        {
            return new NotificationParseResult(false, ErrorReason: "В Payload отсутствует поле schemaVersion.");
        }

        if (schemaVersion != SupportedSchemaVersion)
        {
            return new NotificationParseResult(false, ErrorReason: $"Неподдерживаемая версия схемы Payload: {schemaVersion}.");
        }

        if (!root.TryGetProperty("analysisId", out var analysisIdProp) || !analysisIdProp.TryGetInt32(out var analysisId) ||
            !root.TryGetProperty("projectId", out var projectIdProp) || !projectIdProp.TryGetInt32(out var projectId) ||
            !root.TryGetProperty("projectName", out var projectNameProp) || projectNameProp.ValueKind != JsonValueKind.String ||
            !root.TryGetProperty("status", out var statusProp) || statusProp.ValueKind != JsonValueKind.String)
        {
            return new NotificationParseResult(false, ErrorReason: "В Payload отсутствуют обязательные поля анализа.");
        }

        int? commitId = root.TryGetProperty("commitId", out var commitIdProp) && commitIdProp.TryGetInt32(out var parsedCommitId)
            ? parsedCommitId
            : null;

        string? commitHash = root.TryGetProperty("commitHash", out var commitHashProp) && commitHashProp.ValueKind == JsonValueKind.String
            ? commitHashProp.GetString()
            : null;

        DateTimeOffset? completedAt = null;
        if (root.TryGetProperty("completedAt", out var completedAtProp) && completedAtProp.ValueKind == JsonValueKind.String &&
            DateTimeOffset.TryParse(completedAtProp.GetString(), out var parsedCompletedAt))
        {
            completedAt = parsedCompletedAt;
        }

        int? totalFindings = null;
        int? criticalCount = null;
        int? errorCount = null;
        int? warningCount = null;
        int? infoCount = null;

        if (root.TryGetProperty("summary", out var summaryProp) && summaryProp.ValueKind == JsonValueKind.Object)
        {
            totalFindings = TryReadInt(summaryProp, "totalFindings");
            criticalCount = TryReadInt(summaryProp, "criticalCount");
            errorCount = TryReadInt(summaryProp, "errorCount");
            warningCount = TryReadInt(summaryProp, "warningCount");
            infoCount = TryReadInt(summaryProp, "infoCount");
        }

        string? errorMessage = root.TryGetProperty("errorMessage", out var errorProp) && errorProp.ValueKind == JsonValueKind.String
            ? errorProp.GetString()
            : null;

        return new NotificationParseResult(
            true,
            new ParsedBotNotification(
                item.Id.Value,
                item.NotificationType.Value,
                schemaVersion,
                analysisId,
                commitId,
                commitHash,
                projectId,
                projectNameProp.GetString()!,
                statusProp.GetString()!,
                completedAt,
                totalFindings,
                criticalCount,
                errorCount,
                warningCount,
                infoCount,
                errorMessage));
    }

    private static bool TryGetJsonObject(object? payload, out JsonElement root)
    {
        if (payload is JsonElement element && element.ValueKind == JsonValueKind.Object)
        {
            root = element;
            return true;
        }

        if (payload is string rawJson && !string.IsNullOrWhiteSpace(rawJson))
        {
            try
            {
                using var doc = JsonDocument.Parse(rawJson);
                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    root = doc.RootElement.Clone();
                    return true;
                }
            }
            catch (JsonException)
            {
                root = default;
                return false;
            }
        }

        if (payload is not null)
        {
            try
            {
                var serialized = JsonSerializer.SerializeToElement(payload);
                if (serialized.ValueKind == JsonValueKind.Object)
                {
                    root = serialized;
                    return true;
                }
            }
            catch
            {
                root = default;
                return false;
            }
        }

        root = default;
        return false;
    }

    private static int? TryReadInt(JsonElement obj, string propertyName)
    {
        return obj.TryGetProperty(propertyName, out var prop) && prop.TryGetInt32(out var value)
            ? value
            : null;
    }
}
