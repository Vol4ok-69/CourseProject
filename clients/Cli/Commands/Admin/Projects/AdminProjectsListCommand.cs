using System.Net;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Commands.Projects;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Admin.Projects;

public sealed class AdminProjectsListCommand : AsyncCommand<AdminProjectsListCommandSettings>
{
    private readonly CliApiClientFactory _clientFactory;

    public AdminProjectsListCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal AdminProjectsListCommand(CliApiClientFactory clientFactory)
    {
        _clientFactory = clientFactory;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        AdminProjectsListCommandSettings settings,
        CancellationToken cancellationToken)
    {
        if (settings.OwnerId is <= 0)
        {
            Console.Error.WriteLine("Owner ID must be a positive integer.");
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
            var relativePath = settings.OwnerId.HasValue
                ? $"api/projects/owner/{settings.OwnerId.Value}"
                : "api/projects?all=true";

            var requestUri = new Uri(scope.BaseUri, relativePath).AbsoluteUri;

            var response = await scope.ApiClient.SendAsync<List<ProjectDto>>(
                HttpMethod.Get,
                requestUri,
                cancellationToken: cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Failed to retrieve projects.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.OK || response.Data is null)
            {
                Console.Error.WriteLine("Failed to retrieve projects: unexpected API response.");
                return ExitCodes.ApiError;
            }

            ProjectOutput.WriteList(scope.Configuration.Output.Format, response.Data);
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
