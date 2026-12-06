using System.ComponentModel;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Admin.Users;

public sealed class AdminUsersListCommandSettings : CliCommandSettings
{
    [CommandOption("--page <NUMBER>")]
    [Description("Номер страницы (начиная с 1).")]
    [DefaultValue(1)]
    public int Page { get; init; } = 1;

    [CommandOption("--page-size <NUMBER>")]
    [Description("Количество элементов на странице.")]
    [DefaultValue(20)]
    public int PageSize { get; init; } = 20;
}

public sealed class AdminUsersGetCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<ID>")]
    [Description("ID пользователя.")]
    public int Id { get; init; }
}

public sealed class AdminUsersUpdateCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<ID>")]
    [Description("ID пользователя.")]
    public int Id { get; init; }

    [CommandOption("--username <USERNAME>")]
    [Description("Новое имя пользователя (от 3 до 50 символов).")]
    public string? Username { get; init; }
}

public sealed class AdminUsersRoleSetCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<ID>")]
    [Description("ID пользователя.")]
    public int Id { get; init; }

    [CommandOption("--role-id <ROLE_ID>")]
    [Description("ID новой роли.")]
    public int RoleId { get; init; }
}

public sealed class AdminUsersDeleteCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<ID>")]
    [Description("ID пользователя.")]
    public int Id { get; init; }

    [CommandOption("--yes")]
    [Description("Подтвердить удаление пользователя без интерактивного запроса.")]
    public bool Confirm { get; init; }
}
