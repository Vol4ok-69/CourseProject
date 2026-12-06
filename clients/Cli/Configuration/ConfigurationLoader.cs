
using System.Text.Json;

namespace NetScope.Cli.Configuration;

public static class ConfigurationLoader
{
    private const string ApiUrlEnvironmentVariable = "NETSCOPE_API_BASE_URL";
    private const string OutputFormatEnvironmentVariable = "NETSCOPE_OUTPUT_FORMAT";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static bool TryLoad(
        string? commandLineApiUrl,
        string? commandLineOutputFormat,
        out CliConfiguration configuration,
        out string? error)
    {
        return TryLoad(
            ConfigurationPathResolver.GetConfigurationFilePath(),
            commandLineApiUrl,
            commandLineOutputFormat,
            out configuration,
            out error);
    }

    internal static bool TryLoad(
        string configurationPath,
        string? commandLineApiUrl,
        string? commandLineOutputFormat,
        out CliConfiguration configuration,
        out string? error)
    {
        configuration = new CliConfiguration();
        error = null;

        if (File.Exists(configurationPath))
        {
            try
            {
                var json = File.ReadAllText(configurationPath);

                configuration = JsonSerializer.Deserialize<CliConfiguration>(json, JsonOptions)
                    ?? new CliConfiguration();
            }
            catch (JsonException exception)
            {
                error = $"Configuration file contains invalid JSON: {exception.Message}";
                return false;
            }
            catch (IOException exception)
            {
                error = $"Не удалось прочитать конфигурационный файл: {exception.Message}";
                return false;
            }
            catch (UnauthorizedAccessException exception)
            {
                error = $"Нет доступа к конфигурационному файлу: {exception.Message}";
                return false;
            }
        }

        configuration.Api ??= new CliConfiguration.ApiConfiguration();
        configuration.Output ??= new CliConfiguration.OutputConfiguration();

        var environmentApiUrl = Environment.GetEnvironmentVariable(ApiUrlEnvironmentVariable);

        var environmentOutputFormat = Environment.GetEnvironmentVariable(OutputFormatEnvironmentVariable);

        configuration.Api.BaseUrl = FirstNotEmpty(
            commandLineApiUrl,
            environmentApiUrl,
            configuration.Api.BaseUrl);

        configuration.Output.Format = FirstNotEmpty(
            commandLineOutputFormat,
            environmentOutputFormat,
            configuration.Output.Format) ?? "table";

        configuration.Output.Format = configuration.Output.Format.Trim().ToLowerInvariant();

        if (configuration.Output.Format is not ("table" or "json"))
        {
            error = "Формат вывода должен быть 'table' или 'json'.";
            return false;
        }

        return true;
    }

    private static string? FirstNotEmpty(params string?[] values)
    {
        return values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?.Trim();
    }
}
