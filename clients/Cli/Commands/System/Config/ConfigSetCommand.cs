using NetScope.Cli.Common;
using NetScope.Cli.Configuration;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.System.Config;

public sealed class ConfigSetCommand : Command<ConfigSetCommandSettings>
{
    private readonly CliConfigService _configService;

    public ConfigSetCommand()
        : this(new CliConfigService())
    {
    }

    internal ConfigSetCommand(CliConfigService configService)
    {
        _configService = configService;
    }

    public override int Execute(CommandContext context, ConfigSetCommandSettings settings, CancellationToken cancellationToken)
    {
        if (!_configService.TrySet(settings.Key, settings.Value, out var canonicalKey, out var normalizedValue, out var error))
        {
            Console.Error.WriteLine(error);
            return ExitCodes.InvalidArguments;
        }

        Console.WriteLine($"Настройка {canonicalKey} успешно обновлена: {normalizedValue}");
        return ExitCodes.Success;
    }
}
