namespace NetScope.Backend.Application.Interfaces;

/// <summary>
/// Сервис хэширования и проверки паролей пользователей.
/// </summary>
public interface IPasswordHasher
{
    /// <summary>
    /// Вычисляет криптографический хэш пароля.
    /// </summary>
    /// <param name="password">Исходный пароль в открытом виде.</param>
    /// <returns>Строковое представление хэша пароля.</returns>
    string Hash(string password);

    /// <summary>
    /// Проверяет соответствие открытого пароля сохранённому хэшу.
    /// </summary>
    /// <param name="password">Проверяемый пароль в открытом виде.</param>
    /// <param name="passwordHash">Сохранённый хэш пароля.</param>
    /// <returns><c>true</c>, если пароль совпадает с хэшем; иначе <c>false</c>.</returns>
    bool Verify(string password, string passwordHash);
}
