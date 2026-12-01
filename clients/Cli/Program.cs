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
});

return await app.RunAsync(args);
