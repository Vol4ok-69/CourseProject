using System.Globalization;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Common;
using Spectre.Console;

namespace NetScope.Cli.Commands.GitHub;

internal static class GitHubStatusPrinter
{
    public static void Write(string outputFormat, GitHubIntegrationStatusDto status)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(CliJson.Serialize(status));
            return;
        }

        var isConnected = status.IsConnected == true;

        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title("Интеграция с GitHub")
            .AddColumn("Поле")
            .AddColumn("Значение");

        table.AddRow("Состояние", isConnected ? "Подключено" : "Не подключено");

        if (isConnected)
        {
            table.AddRow("Пользователь GitHub", status.GitHubUsername ?? string.Empty);
            table.AddRow(
                "Дата подключения",
                status.ConnectedAt?.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture) ?? string.Empty);
        }

        AnsiConsole.Write(table);
    }
}
