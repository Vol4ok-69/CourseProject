using Spectre.Console;

namespace NetScope.Cli.Security;

public static class PasswordInput
{
    public static PasswordInputResult ReadPassword(
        bool fromStdin,
        string prompt = "Password:",
        bool confirm = false,
        string confirmPrompt = "Confirm password:",
        TextReader? stdinReader = null,
        IAnsiConsole? console = null)
    {
        if (fromStdin)
        {
            var reader = stdinReader ?? Console.In;
            var password = reader.ReadLine();

            if (string.IsNullOrEmpty(password))
            {
                return PasswordInputResult.Failure("Password was not provided on standard input.");
            }

            return PasswordInputResult.Success(password);
        }

        if (console is null && Console.IsInputRedirected)
        {
            return PasswordInputResult.Failure(
                "Interactive password input is not available when standard input is redirected. Use --password-stdin.");
        }

        var targetConsole = console ?? AnsiConsole.Console;
        var enteredPassword = PromptSecret(targetConsole, prompt);

        if (string.IsNullOrEmpty(enteredPassword))
        {
            return PasswordInputResult.Failure("Password cannot be empty.");
        }

        if (confirm)
        {
            var confirmedPassword = PromptSecret(targetConsole, confirmPrompt);

            if (!string.Equals(enteredPassword, confirmedPassword, StringComparison.Ordinal))
            {
                return PasswordInputResult.Failure("Passwords do not match.");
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
                    "Standard input must contain two non-empty lines: current password followed by new password.");
            }

            if (reader.ReadLine() is not null)
            {
                return PasswordChangeInputResult.Failure(
                    "Standard input must contain exactly two lines: current password followed by new password.");
            }

            return PasswordChangeInputResult.Success(currentPassword, newPassword);
        }

        if (console is null && Console.IsInputRedirected)
        {
            return PasswordChangeInputResult.Failure(
                "Interactive password input is not available when standard input is redirected. Use --password-stdin.");
        }

        var targetConsole = console ?? AnsiConsole.Console;
        var current = PromptSecret(targetConsole, "Current password:");

        if (string.IsNullOrEmpty(current))
        {
            return PasswordChangeInputResult.Failure("Current password cannot be empty.");
        }

        var next = PromptSecret(targetConsole, "New password:");

        if (string.IsNullOrEmpty(next))
        {
            return PasswordChangeInputResult.Failure("New password cannot be empty.");
        }

        var confirmed = PromptSecret(targetConsole, "Confirm new password:");

        if (!string.Equals(next, confirmed, StringComparison.Ordinal))
        {
            return PasswordChangeInputResult.Failure("New passwords do not match.");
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
