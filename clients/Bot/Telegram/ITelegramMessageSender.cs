using Telegram.Bot.Types.ReplyMarkups;

namespace NetScope.Bot.Telegram;

/// <summary>
/// Контракт отправки и обновления сообщений во внешней платформе Telegram.
/// </summary>
public interface ITelegramMessageSender
{
    Task SendTextAsync(long chatId, string text, CancellationToken cancellationToken = default);

    Task SendMessageAsync(
        long chatId,
        string text,
        InlineKeyboardMarkup? replyMarkup = null,
        CancellationToken cancellationToken = default);

    Task EditMessageAsync(
        long chatId,
        int messageId,
        string text,
        InlineKeyboardMarkup? replyMarkup = null,
        CancellationToken cancellationToken = default);

    Task AnswerCallbackQueryAsync(
        string callbackQueryId,
        string? text = null,
        CancellationToken cancellationToken = default);

    Task SendDocumentAsync(
        long chatId,
        Stream content,
        string fileName,
        string? caption = null,
        CancellationToken cancellationToken = default);
}
