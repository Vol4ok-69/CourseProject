namespace NetScope.Backend.Application.Exceptions;

/// <summary>
/// Категория ошибки прикладной логики интеграции Bot.
/// </summary>
public enum BotIntegrationErrorKind
{
    /// <summary>Пользователь NetScope не найден.</summary>
    UserNotFound,

    /// <summary>Привязка Bot-аккаунта не найдена.</summary>
    BotAccountNotFound,

    /// <summary>Некорректный или несуществующий токен привязки.</summary>
    InvalidLinkToken,

    /// <summary>Срок действия токена привязки истёк.</summary>
    LinkTokenExpired,

    /// <summary>Токен привязки уже был использован.</summary>
    LinkTokenAlreadyUsed,

    /// <summary>Токен привязки был отозван.</summary>
    LinkTokenRevoked,

    /// <summary>У пользователя NetScope уже есть активная привязка к другому Bot-аккаунту.</summary>
    UserAlreadyLinked,

    /// <summary>Внешний Bot-аккаунт уже привязан к другому пользователю NetScope.</summary>
    BotUserAlreadyLinked,

    /// <summary>Запись уведомления в очереди Outbox не найдена.</summary>
    BotNotificationNotFound,

    /// <summary>Уведомление не находится в обработке с указанным токеном захвата.</summary>
    BotNotificationClaimConflict
}

/// <summary>
/// Исключение прикладного уровня при операциях привязки и управления Bot-аккаунтом.
/// </summary>
public sealed class BotIntegrationException : Exception
{
    /// <summary>Категория ошибки интеграции Bot.</summary>
    public BotIntegrationErrorKind Kind { get; }

    /// <summary>
    /// Инициализирует исключение интеграции Bot с указанием категории и сообщения.
    /// </summary>
    /// <param name="kind">Категория ошибки.</param>
    /// <param name="message">Описание ошибки.</param>
    /// <param name="innerException">Внутреннее исключение, вызвавшее ошибку.</param>
    public BotIntegrationException(BotIntegrationErrorKind kind, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Kind = kind;
    }
}
