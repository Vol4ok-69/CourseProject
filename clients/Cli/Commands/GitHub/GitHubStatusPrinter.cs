using System.Globalization;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using Spectre.Console;

namespace NetScope.Cli.Commands.GitHub;

internal static class GitHubStatusPrinter
{
    public static void Write(string outputFormat, GitHubIntegrationStatusDto status)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(JsonSerializer.Serialize(status));
            return;
        }

        var isConnected = status.IsConnected == true;

        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title("GitHub integration")
            .AddColumn("Field")
            .AddColumn("Value");

        table.AddRow("Status", isConnected ? "Connected" : "Not connected");

        if (isConnected)
        {
            table.AddRow("GitHub user", status.GitHubUsername ?? string.Empty);
            table.AddRow(
                "Connected at",
                status.ConnectedAt?.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture) ?? string.Empty);
        }

        AnsiConsole.Write(table);
    }
}
