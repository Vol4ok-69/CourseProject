namespace NetScope.Backend.Application.Common;

/// <summary>
/// Актуальный контекст пользователя NetScope, разрешённый по активной привязке Bot-аккаунта.
/// </summary>
/// <param name="UserId">Идентификатор пользователя NetScope.</param>
/// <param name="Username">Имя пользователя NetScope.</param>
/// <param name="RoleId">Идентификатор роли пользователя.</param>
/// <param name="RoleName">Название роли пользователя.</param>
/// <param name="BotAccountId">Идентификатор записи привязки Bot-аккаунта.</param>
/// <param name="BotUserId">Внешний идентификатор пользователя во внешней платформе Bot.</param>
/// <param name="BotChatId">Идентификатор чата для доставки сообщений.</param>
/// <param name="IsNotificationsEnabled">Признак включённых уведомлений для привязки.</param>
public sealed record BotUserContext(
    int UserId,
    string Username,
    int RoleId,
    string RoleName,
    int BotAccountId,
    long BotUserId,
    long BotChatId,
    bool IsNotificationsEnabled)
{
    /// <summary>
    /// Признак наличия у пользователя роли администратора (<c>Admin</c>).
    /// </summary>
    public bool IsAdmin => string.Equals(RoleName, "Admin", StringComparison.OrdinalIgnoreCase);
}
