using System.Globalization;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Common;

namespace NetScope.Cli.Commands.Bot;

internal static class BotOutput
{
    public static void WriteLinkToken(string outputFormat, BotLinkTokenResponseDto dto)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(CliJson.Serialize(dto));
            return;
        }

        Console.WriteLine("Токен привязки создан (одноразовый, отображается только один раз).");
        Console.WriteLine($"Токен: {dto.Token}");
        Console.WriteLine($"Действителен до: {dto.ExpiresAt?.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture)}");

        if (!string.IsNullOrWhiteSpace(dto.DeepLink))
        {
            Console.WriteLine($"Ссылка для привязки: {dto.DeepLink}");
        }

        Console.WriteLine($"Команда в Telegram: /start {dto.Token}");
    }

    public static void WriteStatus(string outputFormat, BotAccountStatusDto status, string? summaryLine = null)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(CliJson.Serialize(status));
            return;
        }

        if (!string.IsNullOrWhiteSpace(summaryLine))
        {
            Console.WriteLine(summaryLine);
        }

        Console.WriteLine($"Привязка Bot: {(status.IsLinked == true ? "Привязан" : "Не привязан")}");

        if (status.IsLinked == true)
        {
            if (!string.IsNullOrWhiteSpace(status.BotUsername))
            {
                Console.WriteLine($"Пользователь Bot: {status.BotUsername}");
            }

            Console.WriteLine($"Уведомления: {(status.IsNotificationsEnabled == true ? "Включены" : "Отключены")}");
            Console.WriteLine($"Дата привязки: {status.LinkedAt?.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture) ?? string.Empty}");
        }
    }

    public static void WriteUnlinked(string outputFormat)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(CliJson.Serialize(new { status = "unlinked" }));
            return;
        }

        Console.WriteLine("Bot-аккаунт отвязан. Все ожидающие уведомления отменены.");
    }
}
