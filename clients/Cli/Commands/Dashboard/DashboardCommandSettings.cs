using System.ComponentModel;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Dashboard;

public sealed class DashboardCommandSettings : CliCommandSettings
{
    [CommandOption("--all")]
    [Description("Агрегировать показатели по всем пользователям (только для администратора).")]
    public bool All { get; set; }
}
