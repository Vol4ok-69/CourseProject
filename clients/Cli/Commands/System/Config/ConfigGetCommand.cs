using NetScope.Cli.Common;
using NetScope.Cli.Configuration;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.System.Config;

public sealed class ConfigGetCommand : Command<ConfigGetCommandSettings>
{
    private readonly CliConfigService _configService;

    public ConfigGetCommand()
        : this(new CliConfigService())
    {
    }

    internal ConfigGetCommand(CliConfigService configService)
    {
        _configService = configService;
    }

    public override int Execute(CommandContext context, ConfigGetCommandSettings settings, CancellationToken cancellationToken)
    {
        if (!_configService.TryGet(settings.Key, out var canonicalKey, out var fileExists, out var value, out var error))
        {
            Console.Error.WriteLine(error);
            return ExitCodes.InvalidArguments;
        }

        if (!fileExists || string.IsNullOrWhiteSpace(value))
        {
            Console.WriteLine($"Настройка {canonicalKey} не задана.");
            return ExitCodes.Success;
        }

        Console.WriteLine(value);
        return ExitCodes.Success;
    }
}
