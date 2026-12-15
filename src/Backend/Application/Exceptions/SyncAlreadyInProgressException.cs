namespace NetScope.Backend.Application.Exceptions;

/// <summary>
/// Исключение, возникающее при попытке запустить синхронизацию проекта, для которого уже выполняется синхронизация.
/// </summary>
public class SyncAlreadyInProgressException : InvalidOperationException
{
    /// <summary>Сообщение об ошибке по умолчанию.</summary>
    public const string DefaultMessage = "Синхронизация данного проекта с GitHub уже выполняется.";

    /// <summary>Инициализирует исключение с сообщением по умолчанию.</summary>
    public SyncAlreadyInProgressException() : base(DefaultMessage)
    {
    }

    /// <summary>Инициализирует исключение с заданным сообщением об ошибке.</summary>
    /// <param name="message">Текст сообщения об ошибке.</param>
    public SyncAlreadyInProgressException(string message) : base(message)
    {
    }

    /// <summary>Инициализирует исключение с заданным сообщением и внутренним исключением.</summary>
    /// <param name="message">Текст сообщения об ошибке.</param>
    /// <param name="innerException">Исключение, вызвавшее текущую ошибку.</param>
    public SyncAlreadyInProgressException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
