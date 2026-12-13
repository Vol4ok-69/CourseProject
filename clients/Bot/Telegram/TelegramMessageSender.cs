using Telegram.Bot;

namespace NetScope.Bot.Telegram;

/// <summary>
/// Адаптер отправки текстовых сообщений через официальный клиент Telegram.Bot.
/// </summary>
public sealed class TelegramMessageSender(ITelegramBotClient botClient) : ITelegramMessageSender
{
    internal const int MaxMessageLength = 4096;

    public async Task SendTextAsync(long chatId, string text, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        var chunks = SplitMessage(text, MaxMessageLength);
        foreach (var chunk in chunks)
        {
            await botClient.SendMessage(
                chatId: chatId,
                text: chunk,
                cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// Разбивает длинное сообщение на части не длиннее <paramref name="maxLength"/> символов,
    /// предпочитая разрыв по символу перевода строки.
    /// </summary>
    internal static IReadOnlyList<string> SplitMessage(string text, int maxLength = MaxMessageLength)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLength);

        if (text.Length <= maxLength)
        {
            return [text];
        }

        var chunks = new List<string>();
        var offset = 0;

        while (offset < text.Length)
        {
            var remaining = text.Length - offset;
            if (remaining <= maxLength)
            {
                chunks.Add(text[offset..]);
                break;
            }

            var splitIndex = text.LastIndexOf('\n', offset + maxLength - 1, maxLength);
            if (splitIndex > offset)
            {
                chunks.Add(text[offset..splitIndex]);
                offset = splitIndex + 1;
            }
            else
            {
                chunks.Add(text.Substring(offset, maxLength));
                offset += maxLength;
            }
        }

        return chunks;
    }
}
