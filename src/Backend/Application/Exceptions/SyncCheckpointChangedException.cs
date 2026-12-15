namespace NetScope.Backend.Application.Exceptions;

/// <summary>
/// Исключение, возникающее при изменении контрольной точки проекта параллельным процессом во время синхронизации.
/// </summary>
public class SyncCheckpointChangedException : InvalidOperationException
{
    /// <summary>Сообщение об ошибке по умолчанию.</summary>
    public const string DefaultMessage = "Контрольная точка проекта была изменена другим процессом во время синхронизации.";

    /// <summary>Инициализирует исключение с сообщением по умолчанию.</summary>
    public SyncCheckpointChangedException() : base(DefaultMessage)
    {
    }

    /// <summary>Инициализирует исключение с заданным сообщением об ошибке.</summary>
    /// <param name="message">Текст сообщения об ошибке.</param>
    public SyncCheckpointChangedException(string message) : base(message)
    {
    }

    /// <summary>Инициализирует исключение с заданным сообщением и внутренним исключением.</summary>
    /// <param name="message">Текст сообщения об ошибке.</param>
    /// <param name="innerException">Исключение, вызвавшее текущую ошибку.</param>
    public SyncCheckpointChangedException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
