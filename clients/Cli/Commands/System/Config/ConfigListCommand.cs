using NetScope.Cli.Common;
using NetScope.Cli.Configuration;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.System.Config;

public sealed class ConfigListCommand : Command<ConfigListCommandSettings>
{
    private readonly CliConfigService _configService;

    public ConfigListCommand()
        : this(new CliConfigService())
    {
    }

    internal ConfigListCommand(CliConfigService configService)
    {
        _configService = configService;
    }

    public override int Execute(CommandContext context, ConfigListCommandSettings settings, CancellationToken cancellationToken)
    {
        if (!_configService.TryList(out var fileExists, out var apiBaseUrl, out var outputFormat, out var error))
        {
            Console.Error.WriteLine(error);
            return ExitCodes.UnexpectedError;
        }

        if (!fileExists)
        {
            Console.WriteLine("Конфигурационный файл не создан.");
            Console.WriteLine("Используются значения по умолчанию и доступные переопределения.");
            return ExitCodes.Success;
        }

        Console.WriteLine($"{CliConfigService.ApiBaseUrlKey}: {apiBaseUrl ?? "(не задано)"}");
        Console.WriteLine($"{CliConfigService.OutputFormatKey}: {outputFormat ?? "(не задано)"}");
        return ExitCodes.Success;
    }
}
