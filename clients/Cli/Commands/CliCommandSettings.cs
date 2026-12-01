
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands;

public abstract class CliCommandSettings : CommandSettings
{
    [CommandOption("--api-url <URL>")]
    public string? ApiUrl { get; set; }

    [CommandOption("--output <FORMAT>")]
    public string? OutputFormat { get; set; }
}
