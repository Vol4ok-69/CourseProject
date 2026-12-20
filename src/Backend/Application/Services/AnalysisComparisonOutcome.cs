using NetScope.Backend.Application.DTOs;

namespace NetScope.Backend.Application.Services;

/// <summary>
/// Возможные исходы операции сравнения анализов проекта.
/// </summary>
public enum AnalysisComparisonOutcome
{
    /// <summary>Сравнение выполнено успешно.</summary>
    Success,

    /// <summary>Передана некорректная комбинация или значения параметров сравнения.</summary>
    InvalidParameters,

    /// <summary>Один из анализов (или предыдущий/последний завершённый анализ) не найден в проекте.</summary>
    NotFound,

    /// <summary>Один или оба анализов не находятся в статусе Completed.</summary>
    NotCompleted
}

/// <summary>
/// Типизированный результат операции сравнения анализов.
/// </summary>
/// <param name="Outcome">Исход операции.</param>
/// <param name="Comparison">Данные сравнения при успешном выполнении.</param>
/// <param name="ErrorDetail">Русскоязычное описание ошибки при неуспешном выполнении.</param>
public sealed record AnalysisComparisonResult(
    AnalysisComparisonOutcome Outcome,
    AnalysisComparisonDto? Comparison = null,
    string? ErrorDetail = null)
{
    /// <summary>Создаёт успешный результат сравнения.</summary>
    public static AnalysisComparisonResult Success(AnalysisComparisonDto comparison)
        => new(AnalysisComparisonOutcome.Success, comparison);

    /// <summary>Создаёт результат ошибки валидации параметров.</summary>
    public static AnalysisComparisonResult InvalidParameters(string detail)
        => new(AnalysisComparisonOutcome.InvalidParameters, ErrorDetail: detail);

    /// <summary>Создаёт результат отсутствия анализа.</summary>
    public static AnalysisComparisonResult NotFound(string detail)
        => new(AnalysisComparisonOutcome.NotFound, ErrorDetail: detail);

    /// <summary>Создаёт результат для незавершённого анализа.</summary>
    public static AnalysisComparisonResult NotCompleted(string detail)
        => new(AnalysisComparisonOutcome.NotCompleted, ErrorDetail: detail);
}
