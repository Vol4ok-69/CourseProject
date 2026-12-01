namespace NetScope.Cli.Common;

public static class ExitCodes
{
    public const int Success = 0;
    public const int UnexpectedError = 1;
    public const int InvalidArguments = 2;
    public const int AuthenticationFailed = 3;
    public const int Forbidden = 4;
    public const int NotFound = 5;
    public const int Conflict = 6;
    public const int ApiError = 7;
    public const int AnalysisFailed = 8;
    public const int Interrupted = 130;
}
