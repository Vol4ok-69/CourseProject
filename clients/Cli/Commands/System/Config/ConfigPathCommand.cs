using NetScope.Cli.Common;
using NetScope.Cli.Configuration;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.System.Config;

public sealed class ConfigPathCommand : Command<ConfigPathCommandSettings>
{
    private readonly CliConfigService _configService;

    public ConfigPathCommand()
        : this(new CliConfigService())
    {
    }

    internal ConfigPathCommand(CliConfigService configService)
    {
        _configService = configService;
    }

    public override int Execute(CommandContext context, ConfigPathCommandSettings settings, CancellationToken cancellationToken)
    {
        Console.WriteLine(_configService.GetPath());
        return ExitCodes.Success;
    }
}
