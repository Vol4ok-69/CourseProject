using System.Security.Cryptography;
using System.Text;
using NetScope.Backend.Application.Configuration;
using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Exceptions;
using NetScope.Backend.Application.Interfaces.Repositories;
using NetScope.Backend.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace NetScope.Backend.Application.Services;

/// <summary>
/// Прикладной сервис управления привязкой учётных записей NetScope к Bot-клиенту и одноразовыми токенами привязки.
/// </summary>
public sealed class BotIntegrationService
{
    private const int TokenEntropyBytes = 32;
    private const int MaxBotUsernameLength = 255;

    private readonly IUserRepository _userRepository;
    private readonly IBotAccountRepository _botAccountRepository;
    private readonly IBotLinkTokenRepository _botLinkTokenRepository;
    private readonly IBotNotificationRepository _botNotificationRepository;
    private readonly BotOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<BotIntegrationService>? _logger;

    /// <summary>
    /// Инициализирует сервис интеграции с Bot-клиентом.
    /// </summary>
    /// <param name="userRepository">Репозиторий пользователей.</param>
    /// <param name="botAccountRepository">Репозиторий привязок Bot-аккаунтов.</param>
    /// <param name="botLinkTokenRepository">Репозиторий одноразовых токенов привязки.</param>
    /// <param name="botNotificationRepository">Репозиторий исходящих уведомлений Bot.</param>
    /// <param name="options">Проверенные параметры конфигурации Bot.</param>
    /// <param name="logger">Логгер событий интеграции.</param>
    /// <param name="timeProvider">Провайдер времени (по умолчанию системный UTC).</param>
    public BotIntegrationService(
        IUserRepository userRepository,
        IBotAccountRepository botAccountRepository,
        IBotLinkTokenRepository botLinkTokenRepository,
        IBotNotificationRepository botNotificationRepository,
        BotOptions options,
        ILogger<BotIntegrationService>? logger = null,
        TimeProvider? timeProvider = null)
    {
        _userRepository = userRepository ?? throw new ArgumentNullException(nameof(userRepository));
        _botAccountRepository = botAccountRepository ?? throw new ArgumentNullException(nameof(botAccountRepository));
        _botLinkTokenRepository = botLinkTokenRepository ?? throw new ArgumentNullException(nameof(botLinkTokenRepository));
        _botNotificationRepository = botNotificationRepository ?? throw new ArgumentNullException(nameof(botNotificationRepository));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Создаёт новый одноразовый токен привязки для пользователя, атомарно отзывая все его предыдущие неиспользованные токены.
    /// </summary>
    /// <param name="userId">Идентификатор авторизованного пользователя NetScope.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Одноразовый токен, срок его действия и deep link (если настроено имя Bot).</returns>
    public async Task<BotLinkTokenResponseDto> CreateLinkTokenAsync(
        int userId,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(userId);

        var user = await _userRepository.GetByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            throw new BotIntegrationException(BotIntegrationErrorKind.UserNotFound, "Пользователь не найден.");
        }

        var rawToken = GenerateBase64UrlToken();
        var tokenHash = ComputeTokenHash(rawToken);
        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        var expiresAt = utcNow.AddMinutes(_options.LinkTokenLifetimeMinutes);

        await using var transaction = await _botAccountRepository.BeginUserSyncTransactionAsync(userId, cancellationToken);

        var revokedCount = await _botLinkTokenRepository.RevokeActiveByUserIdAsync(userId, utcNow, cancellationToken);

        var tokenEntity = new BotLinkToken
        {
            UserId = userId,
            TokenHash = tokenHash,
            CreatedAt = utcNow,
            ExpiresAt = expiresAt
        };

        await _botLinkTokenRepository.AddAsync(tokenEntity, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var deepLink = BuildDeepLink(rawToken);

        if (deepLink is null)
        {
            _logger?.LogWarning(
                "Создан токен привязки Bot (TokenId={TokenId}, UserId={UserId}, ExpiresAt={ExpiresAt}), но Bot:Username не настроен — deepLink не сформирован.",
                tokenEntity.Id,
                userId,
                expiresAt);
        }
        else
        {
            _logger?.LogInformation(
                "Создан токен привязки Bot (TokenId={TokenId}, UserId={UserId}, ExpiresAt={ExpiresAt}, RevokedPrevious={RevokedCount}).",
                tokenEntity.Id,
                userId,
                expiresAt,
                revokedCount);
        }

        return new BotLinkTokenResponseDto
        {
            Token = rawToken,
            ExpiresAt = expiresAt,
            DeepLink = deepLink
        };
    }

    /// <summary>
    /// Возвращает текущее состояние Bot-привязки пользователя NetScope.
    /// </summary>
    /// <param name="userId">Идентификатор пользователя NetScope.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Состояние привязки (при отсутствии активной привязки <c>IsLinked = false</c>).</returns>
    public async Task<BotAccountStatusDto> GetStatusAsync(
        int userId,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(userId);

        var user = await _userRepository.GetByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            throw new BotIntegrationException(BotIntegrationErrorKind.UserNotFound, "Пользователь не найден.");
        }

        var account = await _botAccountRepository.GetByUserIdAsync(userId, cancellationToken);
        return account is null ? CreateUnlinkedStatus() : MapStatus(account);
    }

    /// <summary>
    /// Включает или отключает доставку уведомлений для привязанного Bot-аккаунта пользователя.
    /// </summary>
    /// <param name="userId">Идентификатор пользователя NetScope.</param>
    /// <param name="isEnabled">Требуемое состояние уведомлений.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Обновлённое состояние привязки Bot.</returns>
    public async Task<BotAccountStatusDto> UpdateNotificationsAsync(
        int userId,
        bool isEnabled,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(userId);

        var user = await _userRepository.GetByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            throw new BotIntegrationException(BotIntegrationErrorKind.UserNotFound, "Пользователь не найден.");
        }

        await using var transaction = await _botAccountRepository.BeginUserSyncTransactionAsync(userId, cancellationToken);

        var account = await _botAccountRepository.GetByUserIdAsync(userId, cancellationToken);
        if (account is null)
        {
            throw new BotIntegrationException(BotIntegrationErrorKind.BotAccountNotFound, "Активная привязка Bot-аккаунта не найдена.");
        }

        account.IsNotificationsEnabled = isEnabled;
        await _botAccountRepository.UpdateAsync(account, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        _logger?.LogInformation(
            "Изменена настройка уведомлений Bot (UserId={UserId}, BotUserId={BotUserId}, IsNotificationsEnabled={IsNotificationsEnabled}).",
            userId,
            account.BotUserId,
            account.IsNotificationsEnabled);

        return MapStatus(account);
    }

    /// <summary>
    /// Выполняет отвязку Bot-аккаунта пользователя, отзывает неиспользованные токены
    /// и отменяет все ожидающие/захваченные уведомления с сохранением истории доставки.
    /// </summary>
    /// <param name="userId">Идентификатор пользователя NetScope.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    public async Task UnlinkAsync(
        int userId,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(userId);

        var user = await _userRepository.GetByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            throw new BotIntegrationException(BotIntegrationErrorKind.UserNotFound, "Пользователь не найден.");
        }

        await using var transaction = await _botAccountRepository.BeginUserSyncTransactionAsync(userId, cancellationToken);

        var account = await _botAccountRepository.GetByUserIdAsync(userId, cancellationToken);
        if (account is null)
        {
            throw new BotIntegrationException(BotIntegrationErrorKind.BotAccountNotFound, "Активная привязка Bot-аккаунта не найдена.");
        }

        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        var cancelledCount = await _botNotificationRepository.CancelPendingAndProcessingByUserIdAsync(userId, account.Id, cancellationToken);
        var revokedCount = await _botLinkTokenRepository.RevokeActiveByUserIdAsync(userId, utcNow, cancellationToken);
        await _botAccountRepository.DeleteAsync(account, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        _logger?.LogInformation(
            "Выполнена отвязка Bot-аккаунта (UserId={UserId}, BotUserId={BotUserId}, RevokedTokens={RevokedCount}, CancelledNotifications={CancelledCount}).",
            userId,
            account.BotUserId,
            revokedCount,
            cancelledCount);
    }

    /// <summary>
    /// Выполняет отвязку Bot-аккаунта по внешнему идентификатору Bot-пользователя, отзывает неиспользованные токены
    /// и отменяет все ожидающие/захваченные уведомления с сохранением истории доставки.
    /// </summary>
    /// <param name="botUserId">Внешний идентификатор пользователя во внешней платформе Bot.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    public async Task UnlinkByBotUserIdAsync(
        long botUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(botUserId);

        const int maxAttempts = 2;

        var initialAccount = await _botAccountRepository.GetByBotUserIdAsync(botUserId, cancellationToken);
        if (initialAccount is null)
        {
            throw new BotIntegrationException(BotIntegrationErrorKind.BotAccountNotFound, "Привязка Bot-аккаунта не найдена.");
        }

        var expectedUserId = initialAccount.UserId;

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            await using var transaction = await _botAccountRepository.BeginLinkRedemptionTransactionAsync(
                expectedUserId,
                botUserId,
                cancellationToken);

            var account = await _botAccountRepository.GetByBotUserIdAsync(botUserId, cancellationToken);
            if (account is null)
            {
                throw new BotIntegrationException(BotIntegrationErrorKind.BotAccountNotFound, "Привязка Bot-аккаунта не найдена.");
            }

            if (account.UserId != expectedUserId)
            {
                expectedUserId = account.UserId;

                if (attempt == maxAttempts)
                {
                    throw new BotIntegrationException(
                        BotIntegrationErrorKind.BotAccountNotFound,
                        "Привязка Bot-аккаунта не найдена.");
                }

                continue;
            }

            var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
            var cancelledCount = await _botNotificationRepository.CancelPendingAndProcessingByUserIdAsync(
                account.UserId,
                account.Id,
                cancellationToken);
            var revokedCount = await _botLinkTokenRepository.RevokeActiveByUserIdAsync(
                account.UserId,
                utcNow,
                cancellationToken);

            await _botAccountRepository.DeleteAsync(account, cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            _logger?.LogInformation(
                "Выполнена отвязка Bot-аккаунта со стороны Bot (UserId={UserId}, BotUserId={BotUserId}, RevokedTokens={RevokedTokens}, CancelledNotifications={CancelledNotifications}).",
                account.UserId,
                botUserId,
                revokedCount,
                cancelledCount);

            return;
        }
    }

    /// <summary>
    /// Атомарно погашает одноразовый токен привязки и связывает пользователя NetScope с аккаунтом Bot.
    /// Защищено от конкурентного погашения и конфликтов привязки через транзакцию и блокировки БД.
    /// </summary>
    /// <param name="rawToken">Открытый одноразовый токен привязки.</param>
    /// <param name="botUserId">Внешний идентификатор пользователя во внешней платформе Bot.</param>
    /// <param name="botChatId">Идентификатор чата для доставки уведомлений.</param>
    /// <param name="botUsername">Имя пользователя во внешней платформе Bot (опционально).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Состояние созданной или идемпотентно подтверждённой привязки.</returns>
    public async Task<BotAccountStatusDto> RedeemLinkTokenAsync(
        string rawToken,
        long botUserId,
        long botChatId,
        string? botUsername,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            throw new BotIntegrationException(BotIntegrationErrorKind.InvalidLinkToken, "Токен привязки не может быть пустым.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(botUserId);
        if (botChatId == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(botChatId), "Идентификатор чата Bot не может быть равен нулю.");
        }

        var normalizedBotUsername = NormalizeBotUsername(botUsername);
        var tokenHash = ComputeTokenHash(rawToken.Trim());

        var initialToken = await _botLinkTokenRepository.GetByTokenHashAsync(tokenHash, cancellationToken);
        if (initialToken is null)
        {
            throw new BotIntegrationException(BotIntegrationErrorKind.InvalidLinkToken, "Токен привязки недействителен или не найден.");
        }

        await using var transaction = await _botAccountRepository.BeginLinkRedemptionTransactionAsync(
            initialToken.UserId,
            botUserId,
            cancellationToken);

        var token = await _botLinkTokenRepository.GetByTokenHashForUpdateAsync(tokenHash, cancellationToken);
        if (token is null)
        {
            throw new BotIntegrationException(BotIntegrationErrorKind.InvalidLinkToken, "Токен привязки недействителен или не найден.");
        }

        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;

        if (token.ConsumedAt.HasValue)
        {
            throw new BotIntegrationException(BotIntegrationErrorKind.LinkTokenAlreadyUsed, "Токен привязки уже был использован.");
        }

        if (token.RevokedAt.HasValue)
        {
            throw new BotIntegrationException(BotIntegrationErrorKind.LinkTokenRevoked, "Токен привязки был отозван.");
        }

        if (token.ExpiresAt <= utcNow)
        {
            throw new BotIntegrationException(BotIntegrationErrorKind.LinkTokenExpired, "Срок действия токена привязки истёк.");
        }

        var user = await _userRepository.GetByIdAsync(token.UserId, cancellationToken);
        if (user is null)
        {
            throw new BotIntegrationException(BotIntegrationErrorKind.UserNotFound, "Пользователь не найден.");
        }

        var existingByUser = await _botAccountRepository.GetByUserIdAsync(token.UserId, cancellationToken);
        if (existingByUser is not null)
        {
            if (existingByUser.BotUserId != botUserId)
            {
                _logger?.LogWarning(
                    "Отклонена попытка привязки нового BotUserId={BotUserId} к UserId={UserId}: уже существует активная привязка (BotAccountId={BotAccountId}).",
                    botUserId,
                    token.UserId,
                    existingByUser.Id);

                throw new BotIntegrationException(
                    BotIntegrationErrorKind.UserAlreadyLinked,
                    "У пользователя уже привязан другой Bot-аккаунт. Сначала выполните отвязку.");
            }

            existingByUser.BotChatId = botChatId;
            existingByUser.BotUsername = normalizedBotUsername;
            existingByUser.LastInteractionAt = utcNow;
            await _botAccountRepository.UpdateAsync(existingByUser, cancellationToken);

            token.ConsumedAt = utcNow;
            await _botLinkTokenRepository.UpdateAsync(token, cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            _logger?.LogInformation(
                "Выполнена идемпотентная повторная привязка Bot-аккаунта (UserId={UserId}, BotUserId={BotUserId}, TokenId={TokenId}).",
                token.UserId,
                botUserId,
                token.Id);

            return MapStatus(existingByUser);
        }

        var existingByBotUser = await _botAccountRepository.GetByBotUserIdAsync(botUserId, cancellationToken);
        if (existingByBotUser is not null)
        {
            _logger?.LogWarning(
                "Отклонена попытка привязки BotUserId={BotUserId} к UserId={UserId}: BotUserId уже связан с другим пользователем.",
                botUserId,
                token.UserId);

            throw new BotIntegrationException(
                BotIntegrationErrorKind.BotUserAlreadyLinked,
                "Этот Bot-аккаунт уже привязан к другому пользователю NetScope.");
        }

        var newAccount = new BotAccount
        {
            UserId = token.UserId,
            BotUserId = botUserId,
            BotChatId = botChatId,
            BotUsername = normalizedBotUsername,
            IsNotificationsEnabled = true,
            LinkedAt = utcNow,
            LastInteractionAt = utcNow
        };

        await _botAccountRepository.AddAsync(newAccount, cancellationToken);

        token.ConsumedAt = utcNow;
        await _botLinkTokenRepository.UpdateAsync(token, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        _logger?.LogInformation(
            "Выполнена привязка Bot-аккаунта (UserId={UserId}, BotUserId={BotUserId}, TokenId={TokenId}).",
            token.UserId,
            botUserId,
            token.Id);

        return MapStatus(newAccount);
    }

    /// <summary>
    /// Вычисляет SHA-256 хеш открытого токена в шестнадцатеричном виде нижнего регистра.
    /// </summary>
    /// <param name="rawToken">Открытый токен.</param>
    /// <returns>SHA-256 хеш длиной 64 символа.</returns>
    public static string ComputeTokenHash(string rawToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rawToken);
        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
        return Convert.ToHexStringLower(hashBytes);
    }

    private string? BuildDeepLink(string rawToken)
    {
        if (string.IsNullOrWhiteSpace(_options.Username))
        {
            return null;
        }

        return $"https://t.me/{_options.Username}?start={rawToken}";
    }

    private static string GenerateBase64UrlToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(TokenEntropyBytes);
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private static string? NormalizeBotUsername(string? botUsername)
    {
        if (string.IsNullOrWhiteSpace(botUsername))
        {
            return null;
        }

        var trimmed = botUsername.Trim();
        if (trimmed.Length > MaxBotUsernameLength)
        {
            throw new ArgumentException($"Имя пользователя Bot не должно превышать {MaxBotUsernameLength} символов.", nameof(botUsername));
        }

        return trimmed;
    }

    private static BotAccountStatusDto CreateUnlinkedStatus() => new()
    {
        IsLinked = false,
        BotUsername = null,
        IsNotificationsEnabled = false,
        LinkedAt = null
    };

    private static BotAccountStatusDto MapStatus(BotAccount account) => new()
    {
        IsLinked = true,
        BotUsername = account.BotUsername,
        IsNotificationsEnabled = account.IsNotificationsEnabled,
        LinkedAt = account.LinkedAt
    };
}
