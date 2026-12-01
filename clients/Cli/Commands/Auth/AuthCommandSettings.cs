using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Auth;

public abstract class AuthCommandSettings : CliCommandSettings
{
}

public abstract class AuthPasswordCommandSettings : AuthCommandSettings
{
    [CommandOption("--password-stdin")]
    public bool PasswordStdin { get; set; }
}
