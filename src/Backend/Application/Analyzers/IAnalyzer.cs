using NetScope.Backend.Domain.Enums;

namespace NetScope.Backend.Application.Analyzers;

/// <summary>
/// Базовый контракт статического анализатора кода, БД или конфигурации.
/// </summary>
public interface IAnalyzer
{
    /// <summary>
    /// Тип анализатора, определяющий категорию выполняемых проверок.
    /// </summary>
    AnalyzerType Type { get; }

    /// <summary>
    /// Выполняет анализ репозитория в заданном контексте и возвращает список найденных проблем.
    /// </summary>
    /// <param name="context">Контекст запуска анализа, содержащий путь к репозиторию и метаданные коммита.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Список диагностических находок, обнаруженных анализатором.</returns>
    Task<IReadOnlyList<AnalyzerFinding>> AnalyzeAsync(AnalyzerContext context, CancellationToken cancellationToken = default);
}
