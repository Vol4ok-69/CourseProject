namespace Application.Exceptions;

public sealed class CommitAlreadyExistsException(string message, Exception? innerException = null)
    : Exception(message, innerException);
