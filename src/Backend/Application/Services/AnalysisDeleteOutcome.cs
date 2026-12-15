namespace NetScope.Backend.Application.Services;

/// <summary>
/// Исход попытки удаления задачи анализа.
/// </summary>
public enum AnalysisDeleteOutcome
{
    /// <summary>Анализ успешно удалён.</summary>
    Deleted = 0,

    /// <summary>Анализ не найден или не принадлежит указанному проекту.</summary>
    NotFound = 1,

    /// <summary>Анализ находится в очереди, выполняется или удерживает advisory lock.</summary>
    InProgress = 2
}
