namespace NetScope.Backend.Application.Exceptions;

/// <summary>
/// Исключение, возникающее при попытке удалить или понизить роль последнего администратора системы.
/// </summary>
public class LastAdminProtectionException : InvalidOperationException
{
    /// <summary>Сообщение об ошибке по умолчанию.</summary>
    public const string DefaultMessage = "Невозможно удалить или понизить роль последнего администратора системы.";

    /// <summary>Инициализирует исключение с сообщением по умолчанию.</summary>
    public LastAdminProtectionException() : base(DefaultMessage)
    {
    }

    /// <summary>Инициализирует исключение с заданным сообщением об ошибке.</summary>
    /// <param name="message">Текст сообщения об ошибке.</param>
    public LastAdminProtectionException(string message) : base(message)
    {
    }

    /// <summary>Инициализирует исключение с заданным сообщением и внутренним исключением.</summary>
    /// <param name="message">Текст сообщения об ошибке.</param>
    /// <param name="innerException">Исключение, вызвавшее текущую ошибку.</param>
    public LastAdminProtectionException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
