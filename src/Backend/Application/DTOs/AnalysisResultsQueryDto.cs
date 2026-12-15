using NetScope.Backend.Domain.Enums;

namespace NetScope.Backend.Application.DTOs;

/// <summary>
/// Параметры серверной фильтрации, сортировки и пагинации результатов анализа.
/// </summary>
public class AnalysisResultsQueryDto
{
    /// <summary>
    /// Необязательный фильтр по уровням критичности (пустая коллекция или null — без фильтрации).
    /// </summary>
    public IReadOnlyCollection<Severity>? Severities { get; set; }

    /// <summary>
    /// Поле сортировки: severity, lineNumber, filePath, id (по умолчанию severity).
    /// </summary>
    public string? SortBy { get; set; }

    /// <summary>
    /// Направление сортировки: asc или desc (по умолчанию desc).
    /// </summary>
    public string? SortOrder { get; set; }

    /// <summary>
    /// Номер страницы (начиная с 1).
    /// </summary>
    public int Page { get; set; } = 1;

    /// <summary>
    /// Размер страницы (от 1 до 100, по умолчанию 50).
    /// </summary>
    public int PageSize { get; set; } = 50;
}
