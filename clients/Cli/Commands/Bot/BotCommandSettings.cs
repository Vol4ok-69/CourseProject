using System.ComponentModel;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Bot;

public class BotCommandSettings : CliCommandSettings
{
}

public sealed class BotUnlinkCommandSettings : BotCommandSettings
{
    [CommandOption("-y|--yes")]
    [Description("Подтвердить отвязку Bot-аккаунта без интерактивного запроса.")]
    public bool Confirm { get; set; }
}
