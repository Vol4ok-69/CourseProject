namespace NetScope.Bot.Telegram;

/// <summary>
/// Минимальный контракт отправки текстовых сообщений во внешнюю платформу Telegram.
/// </summary>
public interface ITelegramMessageSender
{
    Task SendTextAsync(long chatId, string text, CancellationToken cancellationToken = default);
}
