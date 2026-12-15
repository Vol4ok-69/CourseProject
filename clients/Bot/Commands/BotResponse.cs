using Telegram.Bot.Types.ReplyMarkups;

namespace NetScope.Bot.Commands;

/// <summary>
/// Ответ обработчика команд и callback-запросов Telegram-бота.
/// </summary>
/// <param name="Text">Текст сообщения для отправки или обновления.</param>
/// <param name="ReplyMarkup">Опциональная inline-клавиатура под сообщением.</param>
/// <param name="CallbackToast">Короткий текст всплывающего уведомления при ответе на CallbackQuery.</param>
/// <param name="EditExistingMessage">Редактировать ли исходное сообщение при обработке CallbackQuery.</param>
public sealed record BotResponse(
    string Text,
    InlineKeyboardMarkup? ReplyMarkup = null,
    string? CallbackToast = null,
    bool EditExistingMessage = true);
