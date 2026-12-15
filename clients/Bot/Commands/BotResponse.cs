using Telegram.Bot.Types.ReplyMarkups;

namespace NetScope.Bot.Commands;

/// <summary>
/// Вложение-файл для отправки пользователю в Telegram (<c>SendDocument</c>).
/// </summary>
/// <param name="FileName">Имя файла с расширением (например, <c>analysis-42.md</c>).</param>
/// <param name="Content">Содержимое файла в байтах (UTF-8).</param>
/// <param name="Caption">Опциональная подпись к файлу.</param>
public sealed record BotFileAttachment(
    string FileName,
    byte[] Content,
    string? Caption = null);

/// <summary>
/// Ответ обработчика команд и callback-запросов Telegram-бота.
/// </summary>
/// <param name="Text">Текст сообщения для отправки или обновления.</param>
/// <param name="ReplyMarkup">Опциональная inline-клавиатура под сообщением.</param>
/// <param name="CallbackToast">Короткий текст всплывающего уведомления при ответе на CallbackQuery.</param>
/// <param name="EditExistingMessage">Редактировать ли исходное сообщение при обработке CallbackQuery.</param>
/// <param name="Document">Опциональный файл отчёта для отправки в чат.</param>
public sealed record BotResponse(
    string Text,
    InlineKeyboardMarkup? ReplyMarkup = null,
    string? CallbackToast = null,
    bool EditExistingMessage = true,
    BotFileAttachment? Document = null);
