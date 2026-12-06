using Application.Interfaces;

namespace Application.Analyzers;

/// <summary>
/// Контекст выполнения анализатора для конкретного коммита и репозитория.
/// </summary>
public class AnalyzerContext
{
    /// <summary>
    /// Локальный путь к рабочей директории репозитория.
    /// </summary>
    public string RepositoryPath { get; init; } = null!;

    /// <summary>
    /// Хэш анализируемого коммита.
    /// </summary>
    public string CommitHash { get; init; } = null!;

    /// <summary>
    /// Относительный путь к целевому проекту или решению внутри репозитория.
    /// </summary>
    public string? ProjectPath { get; init; }

    /// <summary>
    /// Имя класса <c>DbContext</c>, используемое при анализе базы данных.
    /// </summary>
    public string? DbContextClassName { get; init; }

    /// <summary>
    /// Идентификатор текущей задачи анализа.
    /// </summary>
    public int? AnalysisId { get; init; }

    /// <summary>
    /// Уникальный токен выполнения для отслеживания владения рабочей директорией.
    /// </summary>
    public Guid? ExecutionToken { get; init; }

    /// <summary>
    /// Активный guard владения рабочей директорией, удерживаемый AnalysisService (TD-003).
    /// </summary>
    public IAnalysisLeaseGuard? LeaseGuard { get; init; }
}
