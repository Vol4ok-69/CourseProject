using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Common;
using Spectre.Console;

namespace NetScope.Cli.Commands.Admin.Users;

internal static class AdminUserOutput
{
    public static void Write(string outputFormat, UserDto user)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(CliJson.Serialize(user));
            return;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title("User")
            .AddColumn("Field")
            .AddColumn("Value");

        table.AddRow("Id", user.Id?.ToString() ?? string.Empty);
        table.AddRow("Username", user.Username ?? string.Empty);
        table.AddRow("RoleId", user.RoleId?.ToString() ?? string.Empty);
        table.AddRow("RoleName", user.RoleName ?? string.Empty);

        AnsiConsole.Write(table);
    }

    public static void WriteList(string outputFormat, UserDtoPagedResultDto pageResult)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(CliJson.Serialize(pageResult));
            return;
        }

        var items = pageResult.Items?.ToList() ?? [];

        if (items.Count == 0)
        {
            Console.WriteLine("No users found.");
        }
        else
        {
            var table = new Table()
                .Border(TableBorder.Rounded)
                .Title("Users")
                .AddColumn("Id")
                .AddColumn("Username")
                .AddColumn("RoleId")
                .AddColumn("RoleName");

            foreach (var item in items)
            {
                table.AddRow(
                    item.Id?.ToString() ?? string.Empty,
                    item.Username ?? string.Empty,
                    item.RoleId?.ToString() ?? string.Empty,
                    item.RoleName ?? string.Empty);
            }

            AnsiConsole.Write(table);
        }

        Console.WriteLine(
            $"Page: {pageResult.Page ?? 1}, PageSize: {pageResult.PageSize ?? items.Count}, TotalCount: {pageResult.TotalCount ?? items.Count}");
    }
}
