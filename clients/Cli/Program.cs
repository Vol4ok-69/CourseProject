using NetScope.Cli.Commands.Auth;
using NetScope.Cli.Commands.System;
using Spectre.Console.Cli;

var app = new CommandApp();

app.Configure(config =>
{
    config.SetApplicationName("netscope");
    config.SetApplicationVersion(
        typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "0.1.0");

    config.AddBranch("system", branch =>
    {
        branch.SetDescription("System information and diagnostics.");

        branch.AddCommand<HealthCommand>("health")
            .WithDescription("Checks API availability and health.");
    });

    config.AddBranch("auth", branch =>
    {
        branch.SetDescription("Authentication and session management.");

        branch.AddCommand<RegisterCommand>("register")
            .WithDescription("Registers a new user account and signs in.");

        branch.AddCommand<LoginCommand>("login")
            .WithDescription("Signs in with username and password.");

        branch.AddCommand<LogoutCommand>("logout")
            .WithDescription("Signs out and clears the local session.");

        branch.AddCommand<StatusCommand>("status")
            .WithDescription("Checks current authentication status.");

        branch.AddCommand<MeCommand>("me")
            .WithDescription("Displays the current authenticated user.");

        branch.AddBranch("username", usernameBranch =>
        {
            usernameBranch.SetDescription("Manage username.");

            usernameBranch.AddCommand<UsernameUpdateCommand>("update")
                .WithDescription("Updates the current user's username.");
        });

        branch.AddBranch("password", passwordBranch =>
        {
            passwordBranch.SetDescription("Manage password.");

            passwordBranch.AddCommand<PasswordChangeCommand>("change")
                .WithDescription("Changes the current user's password.");
        });
    });
});

return await app.RunAsync(args);
