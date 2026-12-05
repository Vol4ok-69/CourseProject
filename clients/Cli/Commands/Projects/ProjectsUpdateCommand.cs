using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Projects;

public sealed class ProjectsUpdateCommand : AsyncCommand<ProjectsUpdateCommandSettings>
{
    private readonly CliApiClientFactory _clientFactory;

    public ProjectsUpdateCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal ProjectsUpdateCommand(CliApiClientFactory clientFactory)
    {
        _clientFactory = clientFactory;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        ProjectsUpdateCommandSettings settings,
        CancellationToken cancellationToken)
    {
        if (!SelectorPath.IsValid(settings.Id))
        {
            Console.Error.WriteLine("Project selector must not be empty and must be a positive ID when numeric.");
            return ExitCodes.InvalidArguments;
        }

        if (string.IsNullOrWhiteSpace(settings.Name))
        {
            Console.Error.WriteLine("Project name is required (--name).");
            return ExitCodes.InvalidArguments;
        }

        if (string.IsNullOrWhiteSpace(settings.RepoUrl))
        {
            Console.Error.WriteLine("Repository URL is required (--repo-url).");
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
            var requestUri = new Uri(scope.BaseUri, $"api/projects/{SelectorPath.Encode(settings.Id)}").AbsoluteUri;
            var payload = new UpdateProjectDto
            {
                Name = settings.Name.Trim(),
                RepoUrl = settings.RepoUrl.Trim()
            };

            using var content = JsonContent.Create(payload);
            var response = await scope.ApiClient.SendAsync<ProjectDto>(
                HttpMethod.Put,
                requestUri,
                content,
                cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Failed to update project.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.OK || response.Data is null)
            {
                Console.Error.WriteLine("Failed to update project: unexpected API response.");
                return ExitCodes.ApiError;
            }

            ProjectOutput.WriteProject(scope.Configuration.Output.Format, response.Data);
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
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return ExitCodes.Interrupted;
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("API request timed out.");
            return ExitCodes.ApiError;
        }
        catch (Exception)
        {
            Console.Error.WriteLine("An unexpected error occurred while executing the command.");
            return ExitCodes.UnexpectedError;
        }
    }
}
