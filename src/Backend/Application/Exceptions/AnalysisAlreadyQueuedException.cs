namespace NetScope.Backend.Application.Exceptions;

/// <summary>
/// Исключение, возникающее при попытке повторно запустить анализ коммита, для которого уже есть активная задача.
/// </summary>
public class AnalysisAlreadyQueuedException : InvalidOperationException
{
    /// <summary>Сообщение об ошибке по умолчанию.</summary>
    public const string DefaultMessage = "Анализ для данного коммита уже находится в очереди или выполняется.";

    /// <summary>Инициализирует исключение с сообщением по умолчанию.</summary>
    public AnalysisAlreadyQueuedException() : base(DefaultMessage)
    {
    }

    /// <summary>Инициализирует исключение с заданным сообщением об ошибке.</summary>
    /// <param name="message">Текст сообщения об ошибке.</param>
    public AnalysisAlreadyQueuedException(string message) : base(message)
    {
    }

    /// <summary>Инициализирует исключение с заданным сообщением и внутренним исключением.</summary>
    /// <param name="message">Текст сообщения об ошибке.</param>
    /// <param name="innerException">Исключение, вызвавшее текущую ошибку.</param>
    public AnalysisAlreadyQueuedException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
