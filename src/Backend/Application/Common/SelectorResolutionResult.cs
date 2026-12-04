namespace Application.Common;

public sealed class SelectorResolutionResult<T>
{
    public bool IsSuccess => Value is not null && StatusCode == 200;

    public T? Value { get; }

    public int StatusCode { get; }

    public string Title { get; }

    public string Detail { get; }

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

    public static SelectorResolutionResult<T> Success(T value) => new(value);

    public static SelectorResolutionResult<T> Failure(int statusCode, string title, string detail, string errorCode) =>
        new(statusCode, title, detail, errorCode);
}
