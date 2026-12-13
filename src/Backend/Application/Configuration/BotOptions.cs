using System.Text.RegularExpressions;

namespace Application.Configuration;

/// <summary>
/// Параметры конфигурации интеграции Backend с внешним Bot-клиентом.
/// </summary>
public sealed partial class BotOptions
{
    /// <summary>Имя секции конфигурации.</summary>
    public const string SectionName = "Bot";

    /// <summary>Срок действия одноразового токена привязки по умолчанию (в минутах).</summary>
    public const int DefaultLinkTokenLifetimeMinutes = 5;

    /// <summary>Максимально допустимый срок действия токена привязки (в минутах).</summary>
    public const int MaxLinkTokenLifetimeMinutes = 1440;

    /// <summary>
    /// Срок действия одноразового токена привязки в минутах.
    /// </summary>
    public int LinkTokenLifetimeMinutes { get; set; } = DefaultLinkTokenLifetimeMinutes;

    /// <summary>
    /// Публичное имя Bot в Telegram для формирования deep link (без символа <c>@</c>).
    /// Может быть не задано до развёртывания Bot-клиента.
    /// </summary>
    public string? Username { get; set; }

    /// <summary>
    /// Проверяет корректность и нормализует параметры конфигурации Bot.
    /// </summary>
    /// <param name="linkTokenLifetimeMinutes">Срок действия токена привязки в минутах либо <c>null</c> для значения по умолчанию.</param>
    /// <param name="username">Имя Bot во внешней платформе либо <c>null</c>.</param>
    /// <returns>Проверенный и нормализованный экземпляр <see cref="BotOptions"/>.</returns>
    public static BotOptions ValidateAndNormalize(int? linkTokenLifetimeMinutes, string? username)
    {
        var resolvedLifetime = linkTokenLifetimeMinutes ?? DefaultLinkTokenLifetimeMinutes;
        if (resolvedLifetime is < 1 or > MaxLinkTokenLifetimeMinutes)
        {
            throw new InvalidOperationException(
                $"Параметр конфигурации 'Bot:LinkTokenLifetimeMinutes' должен находиться в диапазоне от 1 до {MaxLinkTokenLifetimeMinutes}. " +
                $"Фактическое значение: {resolvedLifetime}.");
        }

        string? normalizedUsername = null;
        if (!string.IsNullOrWhiteSpace(username))
        {
            var candidate = username.Trim();
            if (candidate.StartsWith('@'))
            {
                candidate = candidate[1..];
            }

            if (!BotUsernameRegex().IsMatch(candidate))
            {
                throw new InvalidOperationException(
                    "Параметр конфигурации 'Bot:Username' содержит недопустимые символы. " +
                    "Допускаются только латинские буквы, цифры и символ '_' (длина от 3 до 64 символов).");
            }

            normalizedUsername = candidate;
        }

        return new BotOptions
        {
            LinkTokenLifetimeMinutes = resolvedLifetime,
            Username = normalizedUsername
        };
    }

    [GeneratedRegex("^[A-Za-z0-9_]{3,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex BotUsernameRegex();
}
