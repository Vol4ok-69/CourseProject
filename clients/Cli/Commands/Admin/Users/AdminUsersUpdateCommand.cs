using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Admin.Users;

public sealed class AdminUsersUpdateCommand : AsyncCommand<AdminUsersUpdateCommandSettings>
{
    private readonly CliApiClientFactory _clientFactory;

    public AdminUsersUpdateCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal AdminUsersUpdateCommand(CliApiClientFactory clientFactory)
    {
        _clientFactory = clientFactory;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        AdminUsersUpdateCommandSettings settings,
        CancellationToken cancellationToken)
    {
        if (settings.Id <= 0)
        {
            Console.Error.WriteLine("User ID must be a positive integer.");
            return ExitCodes.InvalidArguments;
        }

        var username = settings.Username?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(username))
        {
            Console.Error.WriteLine("Username is required.");
            return ExitCodes.InvalidArguments;
        }

        if (username.Length < 3 || username.Length > 50)
        {
            Console.Error.WriteLine("Username must be between 3 and 50 characters.");
            return ExitCodes.InvalidArguments;
        }

        try
        {
            var clientResult = await _clientFactory.CreateAuthenticatedAsync(settings, cancellationToken: cancellationToken);

            if (!clientResult.IsSuccess)
            {
                if (clientResult.ExitCode == ExitCodes.AuthenticationFailed)
                {
                    Console.Error.WriteLine("Not signed in. Run 'netscope auth login <USERNAME>' first.");
                }
                else
                {
                    Console.Error.WriteLine(clientResult.ErrorMessage);
                }

                return clientResult.ExitCode;
            }

            using var scope = clientResult.Scope!;
            var requestUri = new Uri(scope.BaseUri, $"api/admin/users/{settings.Id}").AbsoluteUri;
            var payload = new UpdateUserDto { Username = username };

            using var content = JsonContent.Create(payload);
            var response = await scope.ApiClient.SendAsync<UserDto>(
                HttpMethod.Put,
                requestUri,
                content,
                cancellationToken: cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Failed to update user.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.OK || response.Data is null)
            {
                Console.Error.WriteLine("Failed to update user: unexpected API response.");
                return ExitCodes.ApiError;
            }

            AdminUserOutput.Write(scope.Configuration.Output.Format, response.Data);
            return ExitCodes.Success;
        }
        catch (HttpRequestException)
        {
            Console.Error.WriteLine("Unable to connect to the API. Check the API URL and network connection.");
            return ExitCodes.ApiError;
        }
        catch (JsonException)
        {
            Console.Error.WriteLine("API returned an invalid response format.");
            return ExitCodes.ApiError;
        }
    }
}
