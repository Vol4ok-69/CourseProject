using System.ComponentModel;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Rules;

public sealed class RulesGetCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<RULE_ID>")]
    [Description("Идентификатор глобального правила анализа.")]
    public int RuleId { get; init; }
}
