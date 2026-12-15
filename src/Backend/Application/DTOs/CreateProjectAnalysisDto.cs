using System.ComponentModel.DataAnnotations;

namespace NetScope.Backend.Application.DTOs;

/// <summary>
/// Данные для запуска задачи анализа на уровне проекта.
/// </summary>
public class CreateProjectAnalysisDto : IValidatableObject
{
    /// <summary>
    /// Идентификатор коммита. Если не указан совместно с CommitHash, анализируется последний коммит проекта.
    /// </summary>
    [Range(1, int.MaxValue, ErrorMessage = "Идентификатор коммита (commitId) должен быть положительным целым числом.")]
    public int? CommitId { get; set; }

    /// <summary>
    /// Полный или короткий Git-хэш коммита (от 7 до 64 шестнадцатеричных символов).
    /// </summary>
    [StringLength(64, MinimumLength = 7, ErrorMessage = "Хэш коммита (commitHash) должен содержать от 7 до 64 символов.")]
    [RegularExpression(@"\A[0-9a-fA-F]{7,64}\z", ErrorMessage = "Хэш коммита (commitHash) должен содержать только шестнадцатеричные символы.")]
    public string? CommitHash { get; set; }

    /// <summary>
    /// Проверяет взаимную исключительность параметров выбора коммита.
    /// </summary>
    /// <param name="validationContext">Контекст валидации объекта.</param>
    /// <returns>Перечисление ошибок валидации, если одновременно заданы и идентификатор, и хэш коммита.</returns>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (CommitId.HasValue && !string.IsNullOrWhiteSpace(CommitHash))
        {
            yield return new ValidationResult(
                "Запрещено одновременно указывать идентификатор коммита (commitId) и хэш коммита (commitHash). Укажите только один параметр либо оставьте оба пустыми для анализа последнего коммита.",
                [nameof(CommitId), nameof(CommitHash)]);
        }
    }
}
