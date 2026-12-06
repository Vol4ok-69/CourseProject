using Spectre.Console;

namespace NetScope.Cli.Security;

public static class SecretInput
{
    public static SecretInputResult ReadSecret(
        string prompt,
        IAnsiConsole? console = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);

        if (console is null && Console.IsInputRedirected)
        {
            return SecretInputResult.Failure(
                "Интерактивный ввод секрета недоступен при перенаправленном стандартном вводе.");
        }

        var targetConsole = console ?? AnsiConsole.Console;
        var value = targetConsole.Prompt(
            new TextPrompt<string>(prompt)
                .Secret()
                .AllowEmpty());

        if (string.IsNullOrWhiteSpace(value))
        {
            return SecretInputResult.Failure("Значение не может быть пустым.");
        }

        return SecretInputResult.Success(value);
    }
}

public sealed class SecretInputResult
{
    private SecretInputResult(bool isSuccess, string? value, string? errorMessage)
    {
        IsSuccess = isSuccess;
        Value = value;
        ErrorMessage = errorMessage;
    }

    public bool IsSuccess { get; }

    public string? Value { get; }

    public string? ErrorMessage { get; }

    public static SecretInputResult Success(string value)
    {
        return new SecretInputResult(true, value, null);
    }

    public static SecretInputResult Failure(string errorMessage)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorMessage);
        return new SecretInputResult(false, null, errorMessage);
    }
}
