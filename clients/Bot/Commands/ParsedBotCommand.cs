using System.Text;

namespace NetScope.Bot.Commands;

/// <summary>
/// Разобранная команда пользователя из текстового сообщения Telegram.
/// </summary>
public sealed record ParsedBotCommand(string Name, string[] Args)
{
    /// <summary>
    /// Разбирает текст сообщения, поддерживая формат <c>/command</c>, <c>/command@BotName</c>
    /// и аргументы (в том числе заключённые в двойные кавычки).
    /// </summary>
    public static ParsedBotCommand? TryParse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var trimmed = text.Trim();
        if (!trimmed.StartsWith('/'))
        {
            return null;
        }

        var parts = Tokenize(trimmed);
        if (parts.Count == 0)
        {
            return null;
        }

        var rawCommand = parts[0];
        var atIndex = rawCommand.IndexOf('@');
        var commandName = atIndex >= 0
            ? rawCommand[..atIndex]
            : rawCommand;

        if (commandName.Length < 2)
        {
            return null;
        }

        var args = parts.Count > 1
            ? parts.Skip(1).ToArray()
            : [];

        return new ParsedBotCommand(commandName.ToLowerInvariant(), args);
    }

    private static List<string> Tokenize(string input)
    {
        var tokens = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;
        var hasContent = false;

        foreach (var ch in input)
        {
            if (ch == '"')
            {
                inQuotes = !inQuotes;
                hasContent = true;
                continue;
            }

            if (!inQuotes && char.IsWhiteSpace(ch))
            {
                if (hasContent)
                {
                    tokens.Add(current.ToString());
                    current.Clear();
                    hasContent = false;
                }

                continue;
            }

            current.Append(ch);
            hasContent = true;
        }

        if (hasContent)
        {
            tokens.Add(current.ToString());
        }

        return tokens;
    }
}
