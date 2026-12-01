using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.GitHub;

public class GitHubCommandSettings : CliCommandSettings
{
}

public sealed class GitHubDisconnectCommandSettings : GitHubCommandSettings
{
    [CommandOption("-y|--yes")]
    public bool Confirm { get; set; }
}
