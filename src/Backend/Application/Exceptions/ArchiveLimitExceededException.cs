namespace NetScope.Backend.Application.Exceptions;

/// <summary>
/// Исключение, возникающее при превышении допустимых квот размера архива или извлекаемых файлов.
/// </summary>
public class ArchiveLimitExceededException : Exception
{
    /// <summary>Сообщение об ошибке по умолчанию.</summary>
    public const string DefaultMessage = "Превышен лимит размера или количества файлов архива репозитория.";

    /// <summary>Инициализирует исключение с сообщением по умолчанию.</summary>
    public ArchiveLimitExceededException() : base(DefaultMessage)
    {
    }

    /// <summary>Инициализирует исключение с заданным сообщением об ошибке.</summary>
    /// <param name="message">Текст сообщения об ошибке.</param>
    public ArchiveLimitExceededException(string message) : base(message)
    {
    }

    /// <summary>Инициализирует исключение с заданным сообщением и внутренним исключением.</summary>
    /// <param name="message">Текст сообщения об ошибке.</param>
    /// <param name="innerException">Исключение, вызвавшее текущую ошибку.</param>
    public ArchiveLimitExceededException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
