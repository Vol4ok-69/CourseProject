using System.ComponentModel;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Admin.Projects;

public sealed class AdminProjectsListCommandSettings : CliCommandSettings
{
    [CommandOption("--owner <OWNER_ID>")]
    [Description("Фильтровать проекты по ID пользователя-владельца.")]
    public int? OwnerId { get; init; }

    [CommandOption("--page <PAGE>")]
    [Description("Номер страницы (по умолчанию 1).")]
    public int Page { get; init; } = 1;

    [CommandOption("--page-size <PAGE_SIZE>")]
    [Description("Размер страницы (по умолчанию 20, максимум 100).")]
    public int PageSize { get; init; } = 20;
}
