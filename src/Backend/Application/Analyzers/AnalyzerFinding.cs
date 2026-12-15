using NetScope.Backend.Domain.Enums;

namespace NetScope.Backend.Application.Analyzers;

/// <summary>
/// Единичная диагностическая находка, сформированная анализатором.
/// </summary>
public class AnalyzerFinding
{
    /// <summary>
    /// Относительный путь к файлу, в котором обнаружена проблема.
    /// </summary>
    public string FilePath { get; init; } = null!;

    /// <summary>
    /// Номер строки в файле, к которой относится находка.
    /// </summary>
    public int LineNumber { get; init; }

    /// <summary>
    /// Номер столбца в файле (1-based), если анализатор его определяет.
    /// </summary>
    public int? ColumnNumber { get; init; }

    /// <summary>
    /// Исходный код диагностики компилятора или движка (например, <c>CS1002</c>, <c>CS0161</c>).
    /// </summary>
    public string? DiagnosticCode { get; init; }

    /// <summary>
    /// Код правила, по которому сформирована находка.
    /// </summary>
    public string Rule { get; init; } = null!;

    /// <summary>
    /// Текстовое описание обнаруженной проблемы.
    /// </summary>
    public string Message { get; init; } = null!;

    /// <summary>
    /// Уровень критичности находки.
    /// </summary>
    public Severity Severity { get; init; }

    /// <summary>
    /// Рекомендация по исправлению проблемы, если она предусмотрена правилом.
    /// </summary>
    public string? Recommendation { get; init; }
}
