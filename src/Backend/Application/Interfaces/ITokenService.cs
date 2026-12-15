using NetScope.Backend.Domain.Entities;

namespace NetScope.Backend.Application.Interfaces;

/// <summary>
/// Сервис генерации JWT-токенов для аутентификации пользователей.
/// </summary>
public interface ITokenService
{
    /// <summary>
    /// Формирует подписанный JWT-токен доступа для указанного пользователя.
    /// </summary>
    /// <param name="user">Сущность пользователя, включая идентификатор, имя и роль.</param>
    /// <returns>Строковое представление JWT-токена.</returns>
    string GenerateToken(User user);
}
