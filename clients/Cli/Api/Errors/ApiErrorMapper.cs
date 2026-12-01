using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using System.Net;

namespace NetScope.Cli.Api.Errors;

public static class ApiErrorMapper
{
    public static int Map(ApiError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return error.StatusCode switch
        {
            HttpStatusCode.Unauthorized => ExitCodes.AuthenticationFailed,
            HttpStatusCode.Forbidden => ExitCodes.Forbidden,
            HttpStatusCode.NotFound => ExitCodes.NotFound,
            HttpStatusCode.Conflict => ExitCodes.Conflict,
            _ => ExitCodes.ApiError
        };
    }
}
