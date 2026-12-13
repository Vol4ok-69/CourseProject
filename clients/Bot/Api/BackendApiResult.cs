using System.Net;

namespace NetScope.Bot.Api;

/// <summary>
/// Описание ошибки взаимодействия с REST API Backend NetScope.
/// </summary>
public sealed record BackendApiError(
    HttpStatusCode StatusCode,
    string? Code,
    string Message,
    bool IsNetworkError = false);

/// <summary>
/// Результат вызова Backend API без полезной нагрузки ответа.
/// </summary>
public sealed record BackendApiResult(bool IsSuccess, BackendApiError? Error = null)
{
    public static BackendApiResult Success() => new(true);

    public static BackendApiResult Failure(BackendApiError error) => new(false, error);
}

/// <summary>
/// Результат вызова Backend API с типизированной полезной нагрузкой.
/// </summary>
public sealed record BackendApiResult<T>(bool IsSuccess, T? Value = default, BackendApiError? Error = null)
{
    public static BackendApiResult<T> Success(T value) => new(true, value);

    public static BackendApiResult<T> Failure(BackendApiError error) => new(false, default, error);
}
