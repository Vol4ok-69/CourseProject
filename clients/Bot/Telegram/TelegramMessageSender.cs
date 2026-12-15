using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;

namespace NetScope.Bot.Telegram;

/// <summary>
/// Адаптер отправки и редактирования сообщений через официальный клиент Telegram.Bot.
/// </summary>
public sealed class TelegramMessageSender(ITelegramBotClient botClient) : ITelegramMessageSender
{
    internal const int MaxMessageLength = 4096;

    public Task SendTextAsync(long chatId, string text, CancellationToken cancellationToken = default) =>
        SendMessageAsync(chatId, text, replyMarkup: null, cancellationToken);

    public async Task SendMessageAsync(
        long chatId,
        string text,
        InlineKeyboardMarkup? replyMarkup = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        var chunks = SplitMessage(text, MaxMessageLength);
        for (var i = 0; i < chunks.Count; i++)
        {
            var isLastChunk = i == chunks.Count - 1;
            await botClient.SendMessage(
                chatId: chatId,
                text: chunks[i],
                replyMarkup: isLastChunk ? replyMarkup : null,
                cancellationToken: cancellationToken);
        }
    }

    public async Task EditMessageAsync(
        long chatId,
        int messageId,
        string text,
        InlineKeyboardMarkup? replyMarkup = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        if (text.Length > MaxMessageLength)
        {
            await SendMessageAsync(chatId, text, replyMarkup, cancellationToken);
            return;
        }

        try
        {
            await botClient.EditMessageText(
                chatId: chatId,
                messageId: messageId,
                text: text,
                replyMarkup: replyMarkup,
                cancellationToken: cancellationToken);
        }
        catch (ApiRequestException ex) when (ex.Message.Contains("message is not modified", StringComparison.OrdinalIgnoreCase))
        {
            // Сообщение уже содержит актуальный текст и клавиатуру.
        }
        catch (ApiRequestException)
        {
            await SendMessageAsync(chatId, text, replyMarkup, cancellationToken);
        }
    }

    public async Task AnswerCallbackQueryAsync(
        string callbackQueryId,
        string? text = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(callbackQueryId))
        {
            return;
        }

        await botClient.AnswerCallbackQuery(
            callbackQueryId: callbackQueryId,
            text: text,
            cancellationToken: cancellationToken);
    }

    public async Task SendDocumentAsync(
        long chatId,
        Stream content,
        string fileName,
        string? caption = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

        await botClient.SendDocument(
            chatId: chatId,
            document: InputFile.FromStream(content, fileName),
            caption: caption,
            cancellationToken: cancellationToken);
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
