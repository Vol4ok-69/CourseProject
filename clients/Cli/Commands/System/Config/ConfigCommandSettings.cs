using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.System.Config;

public sealed class ConfigPathCommandSettings : CommandSettings
{
}

public sealed class ConfigListCommandSettings : CommandSettings
{
}

public sealed class ConfigGetCommandSettings : CommandSettings
{
    [CommandArgument(0, "<KEY>")]
    public string Key { get; set; } = string.Empty;
}

public sealed class ConfigSetCommandSettings : CommandSettings
{
    [CommandArgument(0, "<KEY>")]
    public string Key { get; set; } = string.Empty;

    [CommandArgument(1, "<VALUE>")]
    public string Value { get; set; } = string.Empty;
}

public sealed class ConfigUnsetCommandSettings : CommandSettings
{
    [CommandArgument(0, "<KEY>")]
    public string Key { get; set; } = string.Empty;
}
