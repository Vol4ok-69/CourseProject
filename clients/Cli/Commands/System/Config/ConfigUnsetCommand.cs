using NetScope.Cli.Common;
using NetScope.Cli.Configuration;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.System.Config;

public sealed class ConfigUnsetCommand : Command<ConfigUnsetCommandSettings>
{
    private readonly CliConfigService _configService;

    public ConfigUnsetCommand()
        : this(new CliConfigService())
    {
    }

    internal ConfigUnsetCommand(CliConfigService configService)
    {
        _configService = configService;
    }

    public override int Execute(CommandContext context, ConfigUnsetCommandSettings settings, CancellationToken cancellationToken)
    {
        if (!_configService.TryUnset(settings.Key, out var canonicalKey, out var fileExists, out var removed, out var error))
        {
            Console.Error.WriteLine(error);
            return ExitCodes.InvalidArguments;
        }

        if (!fileExists || !removed)
        {
            Console.WriteLine($"Настройка {canonicalKey} не задана.");
            return ExitCodes.Success;
        }

        Console.WriteLine($"Настройка {canonicalKey} успешно удалена.");
        return ExitCodes.Success;
    }
}
