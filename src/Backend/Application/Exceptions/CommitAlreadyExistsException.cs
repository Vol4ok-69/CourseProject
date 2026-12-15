namespace NetScope.Backend.Application.Exceptions;

/// <summary>
/// Исключение, возникающее при попытке зарегистрировать коммит, который уже существует в проекте.
/// </summary>
/// <param name="message">Текст сообщения об ошибке.</param>
/// <param name="innerException">Внутреннее исключение, вызвавшее ошибку.</param>
public sealed class CommitAlreadyExistsException(string message, Exception? innerException = null)
    : Exception(message, innerException);
