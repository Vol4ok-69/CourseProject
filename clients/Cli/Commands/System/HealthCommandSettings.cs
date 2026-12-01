using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.System;

public sealed class HealthCommandSettings : CommandSettings
{
    [CommandOption("--api-url <URL>")]
    public string? ApiUrl { get; set; }
}
