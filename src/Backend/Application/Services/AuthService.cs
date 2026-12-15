using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Interfaces;
using NetScope.Backend.Application.Interfaces.Repositories;
using NetScope.Backend.Domain.Entities;

namespace NetScope.Backend.Application.Services;

/// <summary>
/// Сервис аутентификации, регистрации и управления учётными данными пользователей.
/// </summary>
/// <param name="userRepository">Репозиторий пользователей.</param>
/// <param name="passwordHasher">Сервис хэширования паролей.</param>
/// <param name="tokenService">Сервис генерации JWT-токенов.</param>
public class AuthService(IUserRepository userRepository, IPasswordHasher passwordHasher, ITokenService tokenService)
{
    /// <summary>
    /// Регистрирует нового пользователя с ролью по умолчанию и возвращает токен доступа.
    /// </summary>
    /// <param name="dto">Данные для регистрации (имя пользователя и пароль).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Данные аутентифицированного пользователя и JWT-токен.</returns>
    public async Task<AuthResponseDto> RegisterAsync(RegisterDto dto, CancellationToken cancellationToken = default)
    {
        var existingUser = await userRepository.GetByUsernameAsync(dto.Username, cancellationToken);

        if (existingUser is not null)
        {
            throw new InvalidOperationException("Пользователь с таким именем уже существует.");
        }

        var user = new User
        {
            Username = dto.Username,
            PasswordHash = passwordHasher.Hash(dto.Password),
            RoleId = 2
        };

        await userRepository.AddAsync(user, cancellationToken);

        var createdUser = await userRepository.GetByIdAsync(user.Id, cancellationToken)
            ?? throw new InvalidOperationException("Не удалось получить созданного пользователя.");

        return new AuthResponseDto
        {
            AccessToken = tokenService.GenerateToken(createdUser)
        };
    }

    /// <summary>
    /// Выполняет вход пользователя по имени и паролю.
    /// </summary>
    /// <param name="dto">Учётные данные пользователя.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Данные аутентификации и JWT-токен либо <c>null</c> при неверных учётных данных.</returns>
    public async Task<AuthResponseDto?> LoginAsync(LoginDto dto, CancellationToken cancellationToken = default)
    {
        var user = await userRepository.GetByUsernameAsync(dto.Username, cancellationToken);

        if (user is null || !passwordHasher.Verify(dto.Password, user.PasswordHash))
        {
            return null;
        }

        return new AuthResponseDto
        {
            AccessToken = tokenService.GenerateToken(user)
        };
    }
    /// <summary>
    /// Изменяет имя (логин) текущего пользователя и выпускает обновлённый JWT-токен.
    /// </summary>
    /// <param name="userId">Идентификатор пользователя.</param>
    /// <param name="dto">Новое имя пользователя и текущий пароль для подтверждения.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Обновлённые данные аутентификации либо <c>null</c>, если пользователь не найден или пароль неверен.</returns>
    public async Task<AuthResponseDto?> ChangeUsernameAsync(int userId, ChangeUsernameDto dto, CancellationToken cancellationToken = default)
    {
        var user = await userRepository.GetByIdAsync(userId, cancellationToken);

        if (user is null)
        {
            return null;
        }

        var existingUser = await userRepository.GetByUsernameAsync(dto.Username, cancellationToken);

        if (existingUser is not null && existingUser.Id != userId)
        {
            throw new InvalidOperationException("Пользователь с таким именем уже существует.");
        }

        user.Username = dto.Username;

        await userRepository.UpdateAsync(user, cancellationToken);

        var updatedUser = await userRepository.GetByIdAsync(userId, cancellationToken)
            ?? throw new InvalidOperationException("Не удалось получить обновленного пользователя.");

        return new AuthResponseDto
        {
            AccessToken = tokenService.GenerateToken(updatedUser)
        };
    }

    /// <summary>
    /// Изменяет пароль пользователя после проверки текущего пароля.
    /// </summary>
    /// <param name="userId">Идентификатор пользователя.</param>
    /// <param name="dto">Текущий и новый пароли.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Обновлённые данные аутентификации либо <c>null</c>, если пользователь не найден или текущий пароль неверен.</returns>
    public async Task<AuthResponseDto?> ChangePasswordAsync(int userId, ChangePasswordDto dto, CancellationToken cancellationToken = default)
    {
        var user = await userRepository.GetByIdAsync(userId, cancellationToken);

        if (user is null)
        {
            return null;
        }

        if (!passwordHasher.Verify(dto.CurrentPassword, user.PasswordHash))
        {
            throw new InvalidOperationException("Неверный текущий пароль.");
        }

        user.PasswordHash = passwordHasher.Hash(dto.NewPassword);

        await userRepository.UpdateAsync(user, cancellationToken);

        return new AuthResponseDto
        {
            AccessToken = tokenService.GenerateToken(user)
        };
    }
}
