namespace NetScope.Backend.Application.DTOs;

/// <summary>
/// Результат создания одноразового токена привязки Bot-аккаунта.
/// </summary>
public class BotLinkTokenResponseDto
{
    /// <summary>
    /// Одноразовый токен привязки в формате Base64URL. Возвращается только один раз при создании.
    /// </summary>
    public string Token { get; set; } = null!;

    /// <summary>
    /// Дата и время окончания срока действия токена в формате UTC.
    /// </summary>
    public DateTime ExpiresAt { get; set; }

    /// <summary>
    /// Готовая deep-link ссылка для запуска Bot (<c>https://t.me/&lt;BotUsername&gt;?start=&lt;token&gt;</c>),
    /// либо <c>null</c>, если имя Bot (<c>Bot:Username</c>) не настроено в конфигурации сервера.
    /// </summary>
    public string? DeepLink { get; set; }
}
