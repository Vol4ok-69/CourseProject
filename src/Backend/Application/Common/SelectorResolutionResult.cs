namespace NetScope.Backend.Application.Common;

/// <summary>
/// Результат разрешения строкового селектора сущности (по ID, имени, URL или кодированному селектору).
/// </summary>
/// <typeparam name="T">Тип разрешаемой сущности.</typeparam>
public sealed class SelectorResolutionResult<T>
{
    /// <summary>Признак успешного разрешения селектора.</summary>
    public bool IsSuccess => Value is not null && StatusCode == 200;

    /// <summary>Найденная сущность при успешном разрешении.</summary>
    public T? Value { get; }

    /// <summary>HTTP-код результата разрешения (200 при успехе или код ошибки).</summary>
    public int StatusCode { get; }

    /// <summary>Краткий заголовок ошибки для формирования <c>ProblemDetails</c>.</summary>
    public string Title { get; }

    /// <summary>Подробное описание ошибки разрешения селектора.</summary>
    public string Detail { get; }

    /// <summary>Машиночитаемый код ошибки.</summary>
    public string ErrorCode { get; }

    private SelectorResolutionResult(T value)
    {
        Value = value;
        StatusCode = 200;
        Title = string.Empty;
        Detail = string.Empty;
        ErrorCode = string.Empty;
    }

    private SelectorResolutionResult(int statusCode, string title, string detail, string errorCode)
    {
        Value = default;
        StatusCode = statusCode;
        Title = title;
        Detail = detail;
        ErrorCode = errorCode;
    }

    /// <summary>
    /// Создаёт успешный результат разрешения селектора.
    /// </summary>
    /// <param name="value">Найденная сущность.</param>
    /// <returns>Успешный экземпляр <see cref="SelectorResolutionResult{T}"/>.</returns>
    public static SelectorResolutionResult<T> Success(T value) => new(value);

    /// <summary>
    /// Создаёт результат ошибки разрешения селектора.
    /// </summary>
    /// <param name="statusCode">HTTP-код ошибки.</param>
    /// <param name="title">Заголовок ошибки.</param>
    /// <param name="detail">Подробное описание ошибки.</param>
    /// <param name="errorCode">Машиночитаемый код ошибки.</param>
    /// <returns>Экземпляр <see cref="SelectorResolutionResult{T}"/> с описанием ошибки.</returns>
    public static SelectorResolutionResult<T> Failure(int statusCode, string title, string detail, string errorCode) =>
        new(statusCode, title, detail, errorCode);
}
