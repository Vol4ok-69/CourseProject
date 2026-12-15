namespace NetScope.Backend.Application.Exceptions;

/// <summary>
/// Причина неполноты графа истории коммитов.
/// </summary>
public enum IncompleteHistoryKind
{
    /// <summary>Головной коммит ветки не был получен из удалённого репозитория.</summary>
    HeadNotFetched,

    /// <summary>Обнаружены родительские коммиты, отсутствующие в локальном наборе.</summary>
    UnresolvedParents
}

/// <summary>
/// Исключение, сигнализирующее о том, что обход истории коммитов завершился с неполным графом.
/// </summary>
public class IncompleteHistoryException : InvalidOperationException
{
    /// <summary>Причина неполноты истории.</summary>
    public IncompleteHistoryKind Kind { get; }

    /// <summary>Множество хэшей родительских коммитов, которые не удалось разрешить.</summary>
    public IReadOnlySet<string> UnresolvedParents { get; }

    /// <summary>
    /// Инициализирует исключение с указанием причины неполноты и списка неразрешённых родителей.
    /// </summary>
    /// <param name="kind">Причина неполноты истории.</param>
    /// <param name="message">Текст сообщения об ошибке.</param>
    /// <param name="unresolvedParents">Неразрешённые хэши родительских коммитов.</param>
    public IncompleteHistoryException(IncompleteHistoryKind kind, string message, IReadOnlySet<string>? unresolvedParents = null)
        : base(message)
    {
        Kind = kind;
        UnresolvedParents = unresolvedParents ?? new HashSet<string>();
    }
}
