using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Projects.Rules;

public sealed class ProjectRulesListCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<PROJECT_SELECTOR>")]
    public string ProjectId { get; set; } = string.Empty;
}

public sealed class ProjectRulesGetCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<PROJECT_SELECTOR>")]
    public string ProjectId { get; set; } = string.Empty;

    [CommandArgument(1, "<RULE_ID>")]
    public int RuleId { get; set; }
}

public sealed class ProjectRuleToggleCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<PROJECT_SELECTOR>")]
    public string ProjectId { get; set; } = string.Empty;

    [CommandArgument(1, "<RULE_ID>")]
    public int RuleId { get; set; }
}