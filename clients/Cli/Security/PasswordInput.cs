using System.Text;
using Spectre.Console;

namespace NetScope.Cli.Security;

public static class PasswordInput
{
    public static PasswordInputResult ReadPassword(
        bool fromStdin,
        string prompt = "Пароль:",
        bool confirm = false,
        string confirmPrompt = "Подтвердите пароль:",
        TextReader? stdinReader = null,
        IAnsiConsole? console = null)
    {
        if (fromStdin)
        {
            using var ownedReader = stdinReader is null
                ? new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true, leaveOpen: true)
                : null;
            var reader = stdinReader ?? ownedReader!;
            var password = reader.ReadLine()?.TrimEnd('\r', '\n');

            if (string.IsNullOrEmpty(password))
            {
                return PasswordInputResult.Failure("Пароль не был передан через стандартный ввод.");
            }

            return PasswordInputResult.Success(password);
        }

        if (console is null && Console.IsInputRedirected)
        {
            return PasswordInputResult.Failure(
                "Интерактивный ввод пароля недоступен при перенаправленном стандартном вводе. Используйте --password-stdin.");
        }

        var targetConsole = console ?? AnsiConsole.Console;
        var enteredPassword = PromptSecret(targetConsole, prompt);

        if (string.IsNullOrEmpty(enteredPassword))
        {
            return PasswordInputResult.Failure("Пароль не может быть пустым.");
        }

        if (confirm)
        {
            var confirmedPassword = PromptSecret(targetConsole, confirmPrompt);

            if (!string.Equals(enteredPassword, confirmedPassword, StringComparison.Ordinal))
            {
                return PasswordInputResult.Failure("Пароли не совпадают.");
            }
        }

        return PasswordInputResult.Success(enteredPassword);
    }

    public static PasswordChangeInputResult ReadPasswordChange(
        bool fromStdin,
        TextReader? stdinReader = null,
        IAnsiConsole? console = null)
    {
        if (fromStdin)
        {
            var reader = stdinReader ?? Console.In;
            var currentPassword = reader.ReadLine();
            var newPassword = reader.ReadLine();

            if (string.IsNullOrEmpty(currentPassword) || string.IsNullOrEmpty(newPassword))
            {
                return PasswordChangeInputResult.Failure(
                    "Стандартный ввод должен содержать две непустые строки: текущий пароль, затем новый пароль.");
            }

            if (reader.ReadLine() is not null)
            {
                return PasswordChangeInputResult.Failure(
                    "Стандартный ввод должен содержать ровно две строки: текущий пароль, затем новый пароль.");
            }

            return PasswordChangeInputResult.Success(currentPassword, newPassword);
        }

        if (console is null && Console.IsInputRedirected)
        {
            return PasswordChangeInputResult.Failure(
                "Интерактивный ввод пароля недоступен при перенаправленном стандартном вводе. Используйте --password-stdin.");
        }

        var targetConsole = console ?? AnsiConsole.Console;
        var current = PromptSecret(targetConsole, "Текущий пароль:");

        if (string.IsNullOrEmpty(current))
        {
            return PasswordChangeInputResult.Failure("Текущий пароль не может быть пустым.");
        }

        var next = PromptSecret(targetConsole, "Новый пароль:");

        if (string.IsNullOrEmpty(next))
        {
            return PasswordChangeInputResult.Failure("Новый пароль не может быть пустым.");
        }

        var confirmed = PromptSecret(targetConsole, "Подтвердите новый пароль:");

        if (!string.Equals(next, confirmed, StringComparison.Ordinal))
        {
            return PasswordChangeInputResult.Failure("Новые пароли не совпадают.");
        }

        return PasswordChangeInputResult.Success(current, next);
    }

    private static string PromptSecret(IAnsiConsole console, string prompt)
    {
        return console.Prompt(
            new TextPrompt<string>(prompt)
                .Secret());
    }
}

public sealed class PasswordInputResult
{
    private PasswordInputResult(bool isSuccess, string? password, string? errorMessage)
    {
        IsSuccess = isSuccess;
        Password = password;
        ErrorMessage = errorMessage;
    }

    public bool IsSuccess { get; }

    public string? Password { get; }

    public string? ErrorMessage { get; }

    public static PasswordInputResult Success(string password)
    {
        return new PasswordInputResult(true, password, null);
    }

    public static PasswordInputResult Failure(string errorMessage)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorMessage);
        return new PasswordInputResult(false, null, errorMessage);
    }
}

public sealed class PasswordChangeInputResult
{
    private PasswordChangeInputResult(
        bool isSuccess,
        string? currentPassword,
        string? newPassword,
        string? errorMessage)
    {
        IsSuccess = isSuccess;
        CurrentPassword = currentPassword;
        NewPassword = newPassword;
        ErrorMessage = errorMessage;
    }

    public bool IsSuccess { get; }

    public string? CurrentPassword { get; }

    public string? NewPassword { get; }

    public string? ErrorMessage { get; }

    public static PasswordChangeInputResult Success(string currentPassword, string newPassword)
    {
        return new PasswordChangeInputResult(true, currentPassword, newPassword, null);
    }

    public static PasswordChangeInputResult Failure(string errorMessage)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorMessage);
        return new PasswordChangeInputResult(false, null, null, errorMessage);
    }
}
