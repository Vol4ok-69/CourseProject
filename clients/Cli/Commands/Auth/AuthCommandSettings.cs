using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Auth;

public class AuthCommandSettings : CliCommandSettings
{
}

public class AuthPasswordCommandSettings : AuthCommandSettings
{
    [CommandOption("--password-stdin")]
    public bool PasswordStdin { get; set; }
}
