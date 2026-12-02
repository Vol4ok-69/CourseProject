using System.ComponentModel;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Admin.Users;

public sealed class AdminUsersListCommandSettings : CliCommandSettings
{
    [CommandOption("--page <NUMBER>")]
    [Description("Page number (starts at 1).")]
    [DefaultValue(1)]
    public int Page { get; init; } = 1;

    [CommandOption("--page-size <NUMBER>")]
    [Description("Number of items per page.")]
    [DefaultValue(20)]
    public int PageSize { get; init; } = 20;
}

public sealed class AdminUsersGetCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<ID>")]
    [Description("User ID.")]
    public int Id { get; init; }
}

public sealed class AdminUsersUpdateCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<ID>")]
    [Description("User ID.")]
    public int Id { get; init; }

    [CommandOption("--username <USERNAME>")]
    [Description("New username (3 to 50 characters).")]
    public string? Username { get; init; }
}

public sealed class AdminUsersRoleSetCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<ID>")]
    [Description("User ID.")]
    public int Id { get; init; }

    [CommandOption("--role-id <ROLE_ID>")]
    [Description("New role ID.")]
    public int RoleId { get; init; }
}

public sealed class AdminUsersDeleteCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<ID>")]
    [Description("User ID.")]
    public int Id { get; init; }

    [CommandOption("--yes")]
    [Description("Confirm user deletion without interactive prompt.")]
    public bool Confirm { get; init; }
}
