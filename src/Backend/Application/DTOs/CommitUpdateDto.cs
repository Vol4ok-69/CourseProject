namespace NetScope.Backend.Application.DTOs;

/// <summary>
/// Данные для обновления родительских связей и подтверждения существующего коммита.
/// </summary>
/// <param name="CommitHash">Хэш обновляемого коммита.</param>
/// <param name="ParentHashes">Полный список родительских хэшей коммита.</param>
/// <param name="Message">Сообщение коммита.</param>
public record CommitUpdateDto(string CommitHash, IReadOnlyList<string> ParentHashes, string? Message = null);
