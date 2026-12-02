using System.Net;

namespace NetScope.Cli.Api.Http;

public sealed class ApiResponse<T>
{
    public bool IsSuccess { get; private init; }

    public HttpStatusCode StatusCode { get; private init; }

    public T? Data { get; private init; }

    public ApiError? Error { get; private init; }

    public string? Location { get; private init; }

    public static ApiResponse<T> Success(HttpStatusCode statusCode, T? data, string? location = null)
    {
        return new ApiResponse<T>
        {
            IsSuccess = true,
            StatusCode = statusCode,
            Data = data,
            Location = location
        };
    }

    public static ApiResponse<T> Failure(ApiError error)
    {
        return new ApiResponse<T>
        {
            IsSuccess = false,
            StatusCode = error.StatusCode,
            Error = error
        };
    }
}
