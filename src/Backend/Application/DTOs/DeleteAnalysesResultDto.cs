namespace NetScope.Backend.Application.DTOs;

/// <summary>
/// Результат массового удаления анализов проекта.
/// </summary>
/// <param name="DeletedCount">Количество удалённых анализов.</param>
public record DeleteAnalysesResultDto(int DeletedCount);
