using NetScope.Backend.Application.Common;
using NetScope.Backend.Application.Exceptions;
using NetScope.Backend.Application.Interfaces.Repositories;
using Microsoft.Extensions.Logging;

namespace NetScope.Backend.Application.Services;

/// <summary>
/// Прикладной сервис разрешения внешнего идентификатора пользователя Bot (<c>BotUserId</c>)
/// в актуальный контекст учётной записи NetScope через активную привязку.
/// </summary>
/// <remarks>
/// Единый транспортный контракт для пользовательских интеграционных маршрутов Bot:
/// внешний идентификатор пользователя Bot передаётся в HTTP-заголовке <c>X-NetScope-Bot-User-Id</c>.
/// Клиент не может передавать <c>UserId</c> NetScope напрямую в качестве источника полномочий.
/// </remarks>
public sealed class BotAccessService(
    IBotAccountRepository botAccountRepository,
    IUserRepository userRepository,
    ILogger<BotAccessService>? logger = null)
{
    private readonly IBotAccountRepository _botAccountRepository = botAccountRepository
        ?? throw new ArgumentNullException(nameof(botAccountRepository));
    private readonly IUserRepository _userRepository = userRepository
        ?? throw new ArgumentNullException(nameof(userRepository));
    private readonly ILogger<BotAccessService>? _logger = logger;

    /// <summary>
    /// Разрешает внешний идентификатор пользователя Bot в актуальный контекст пользователя NetScope.
    /// Актуальность привязки и существование пользователя проверяются при каждом вызове.
    /// </summary>
    /// <param name="botUserId">Внешний идентификатор пользователя во внешней платформе Bot.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Актуальный контекст пользователя NetScope.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Если <paramref name="botUserId"/> не является положительным числом.</exception>
    /// <exception cref="BotIntegrationException">
    /// Если активная привязка для <paramref name="botUserId"/> отсутствует или связанный пользователь не найден.
    /// </exception>
    public async Task<BotUserContext> ResolveUserContextAsync(
        long botUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(botUserId);

        var account = await _botAccountRepository.GetByBotUserIdAsync(botUserId, cancellationToken);
        if (account is null)
        {
            _logger?.LogWarning(
                "Отклонён доступ Bot: активная привязка для BotUserId={BotUserId} не найдена.",
                botUserId);

            throw new BotIntegrationException(
                BotIntegrationErrorKind.BotAccountNotFound,
                "Привязка Bot-аккаунта не найдена.");
        }

        var user = await _userRepository.GetByIdAsync(account.UserId, cancellationToken);
        if (user is null)
        {
            _logger?.LogWarning(
                "Отклонён доступ Bot: связанный пользователь для BotUserId={BotUserId} не найден.",
                botUserId);

            throw new BotIntegrationException(
                BotIntegrationErrorKind.BotAccountNotFound,
                "Привязка Bot-аккаунта не найдена.");
        }

        var roleName = user.Role?.Name ?? string.Empty;

        _logger?.LogInformation(
            "Разрешён контекст пользователя Bot (BotUserId={BotUserId}, UserId={UserId}).",
            botUserId,
            user.Id);

        return new BotUserContext(
            UserId: user.Id,
            Username: user.Username,
            RoleId: user.RoleId,
            RoleName: roleName,
            BotAccountId: account.Id,
            BotUserId: account.BotUserId,
            BotChatId: account.BotChatId,
            IsNotificationsEnabled: account.IsNotificationsEnabled);
    }
}
