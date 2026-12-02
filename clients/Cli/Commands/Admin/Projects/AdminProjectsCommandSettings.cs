using System.ComponentModel;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Admin.Projects;

public sealed class AdminProjectsListCommandSettings : CliCommandSettings
{
    [CommandOption("--owner <OWNER_ID>")]
    [Description("Filter projects by owner user ID.")]
    public int? OwnerId { get; init; }
}
