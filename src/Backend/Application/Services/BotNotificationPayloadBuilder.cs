using System.Text.Json;
using System.Text.Json.Serialization;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;

namespace NetScope.Backend.Application.Services;

/// <summary>
/// Агрегированная сводка результатов успешно завершённого анализа для Payload уведомления Bot.
/// </summary>
public sealed record BotAnalysisFindingsSummary(
    [property: JsonPropertyName("totalFindings")] int TotalFindings,
    [property: JsonPropertyName("criticalCount")] int CriticalCount,
    [property: JsonPropertyName("errorCount")] int ErrorCount,
    [property: JsonPropertyName("warningCount")] int WarningCount,
    [property: JsonPropertyName("infoCount")] int InfoCount);

/// <summary>
/// Построитель стабильного версионированного JSON-контракта <c>Payload</c> для исходящих уведомлений Bot.
/// </summary>
public static class BotNotificationPayloadBuilder
{
    /// <summary>Текущая версия схемы JSON для <c>BotNotification.Payload</c>.</summary>
    public const int CurrentSchemaVersion = 1;

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// Формирует сводку количества замечаний по уровням критичности из списка результатов анализа.
    /// </summary>
    /// <param name="results">Список результатов завершённого анализа.</param>
    /// <returns>Сводка замечаний.</returns>
    public static BotAnalysisFindingsSummary BuildSummary(IReadOnlyList<AnalysisResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);

        var criticalCount = 0;
        var errorCount = 0;
        var warningCount = 0;
        var infoCount = 0;

        foreach (var result in results)
        {
            switch (result.Severity)
            {
                case Severity.Critical:
                    criticalCount++;
                    break;
                case Severity.Error:
                    errorCount++;
                    break;
                case Severity.Warning:
                    warningCount++;
                    break;
                case Severity.Info:
                    infoCount++;
                    break;
            }
        }

        return new BotAnalysisFindingsSummary(
            results.Count,
            criticalCount,
            errorCount,
            warningCount,
            infoCount);
    }

    /// <summary>
    /// Сериализует JSON Payload для уведомления о успешном завершении анализа (<c>AnalysisCompleted</c>).
    /// </summary>
    public static string BuildCompletedPayload(
        int analysisId,
        int commitId,
        string commitHash,
        int projectId,
        string projectName,
        DateTime completedAtUtc,
        IReadOnlyList<AnalysisResult> results)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(commitHash);
        ArgumentException.ThrowIfNullOrWhiteSpace(projectName);
        ArgumentNullException.ThrowIfNull(results);

        var payload = new CompletedNotificationPayload(
            CurrentSchemaVersion,
            analysisId,
            commitId,
            commitHash,
            projectId,
            projectName,
            AnalysisStatus.Completed,
            DateTime.SpecifyKind(completedAtUtc, DateTimeKind.Utc),
            BuildSummary(results));

        return JsonSerializer.Serialize(payload, SerializerOptions);
    }

    /// <summary>
    /// Сериализует JSON Payload для уведомления о неуспешном завершении анализа (<c>AnalysisFailed</c>)
    /// с обязательной санитизацией текста ошибки.
    /// </summary>
    public static string BuildFailedPayload(
        int analysisId,
        int commitId,
        string commitHash,
        int projectId,
        string projectName,
        DateTime completedAtUtc,
        string? rawErrorMessage)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(commitHash);
        ArgumentException.ThrowIfNullOrWhiteSpace(projectName);

        var sanitizedError = BotErrorSanitizer.Sanitize(rawErrorMessage);

        var payload = new FailedNotificationPayload(
            CurrentSchemaVersion,
            analysisId,
            commitId,
            commitHash,
            projectId,
            projectName,
            AnalysisStatus.Failed,
            DateTime.SpecifyKind(completedAtUtc, DateTimeKind.Utc),
            sanitizedError);

        return JsonSerializer.Serialize(payload, SerializerOptions);
    }

    private sealed record CompletedNotificationPayload(
        [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
        [property: JsonPropertyName("analysisId")] int AnalysisId,
        [property: JsonPropertyName("commitId")] int CommitId,
        [property: JsonPropertyName("commitHash")] string CommitHash,
        [property: JsonPropertyName("projectId")] int ProjectId,
        [property: JsonPropertyName("projectName")] string ProjectName,
        [property: JsonPropertyName("status")] AnalysisStatus Status,
        [property: JsonPropertyName("completedAt")] DateTime CompletedAt,
        [property: JsonPropertyName("summary")] BotAnalysisFindingsSummary Summary);

    private sealed record FailedNotificationPayload(
        [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
        [property: JsonPropertyName("analysisId")] int AnalysisId,
        [property: JsonPropertyName("commitId")] int CommitId,
        [property: JsonPropertyName("commitHash")] string CommitHash,
        [property: JsonPropertyName("projectId")] int ProjectId,
        [property: JsonPropertyName("projectName")] string ProjectName,
        [property: JsonPropertyName("status")] AnalysisStatus Status,
        [property: JsonPropertyName("completedAt")] DateTime CompletedAt,
        [property: JsonPropertyName("errorMessage")] string? ErrorMessage);
}
