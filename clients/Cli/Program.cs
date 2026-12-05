using NetScope.Cli.Commands.Analyses;
using NetScope.Cli.Commands.Auth;
using NetScope.Cli.Commands.Commits;
using NetScope.Cli.Commands.GitHub;
using NetScope.Cli.Commands.Projects;
using NetScope.Cli.Commands.System;
using NetScope.Cli.Commands.System.Config;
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

        branch.AddBranch("config", configBranch =>
        {
            configBranch.SetDescription("Manages user CLI configuration.");

            configBranch.AddCommand<ConfigPathCommand>("path")
                .WithDescription("Displays the path to the user configuration file.");

            configBranch.AddCommand<ConfigListCommand>("list")
                .WithDescription("Lists settings stored in the configuration file.");

            configBranch.AddCommand<ConfigGetCommand>("get")
                .WithDescription("Gets a stored setting value by key.");

            configBranch.AddCommand<ConfigSetCommand>("set")
                .WithDescription("Sets a configuration setting value.");

            configBranch.AddCommand<ConfigUnsetCommand>("unset")
                .WithDescription("Removes a configuration setting.");
        });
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

    config.AddBranch("github", branch =>
    {
        branch.SetDescription("Manage GitHub integration.");

        branch.AddCommand<GitHubStatusCommand>("status")
            .WithDescription("Displays current GitHub integration status.");

        branch.AddCommand<GitHubConnectCommand>("connect")
            .WithDescription(
                "Connects a GitHub Fine-grained PAT (entered hidden interactively).\n" +
                "Create at: https://github.com/settings/personal-access-tokens/new\n" +
                "Select Resource owner and 'Only select repositories'.\n" +
                "Required permissions: Contents (Read-only), Metadata (Read-only). Other permissions are not needed.");

        branch.AddCommand<GitHubDisconnectCommand>("disconnect")
            .WithDescription("Disconnects the GitHub integration.");
    });

    config.AddBranch("projects", branch =>
    {
        branch.SetDescription("Manage user projects and GitHub commit synchronization.");

        branch.AddCommand<ProjectsListCommand>("list")
            .WithDescription("Lists projects accessible to the current user.");

        branch.AddCommand<ProjectsGetCommand>("get")
            .WithDescription("Displays details of a project by ID, exact name, or GitHub repository URL.");

        branch.AddCommand<ProjectsCreateCommand>("create")
            .WithDescription("Creates a new project.");

        branch.AddCommand<ProjectsUpdateCommand>("update")
            .WithDescription("Updates an existing project.");

        branch.AddCommand<ProjectsDeleteCommand>("delete")
            .WithDescription("Deletes a project by ID, exact name, or GitHub repository URL.");

        branch.AddCommand<ProjectsSyncCommand>("sync")
            .WithDescription("Synchronizes project commit history with GitHub using the backend-stored PAT.");
    });

    config.AddBranch("commits", branch =>
    {
        branch.SetDescription("Manage project commits.");

        branch.AddCommand<CommitsListCommand>("list")
            .WithDescription("Lists commits for a project.");

        branch.AddCommand<CommitsGetCommand>("get")
            .WithDescription("Displays details of a commit by project and commit selectors.");

        branch.AddCommand<CommitsCreateCommand>("create")
            .WithDescription("Creates a new commit record for a project.");
    });

    config.AddBranch("analyses", branch =>
    {
        branch.SetDescription("Manage project analyses.");

        branch.AddCommand<AnalysesRunCommand>("run")
            .WithDescription("Starts a project analysis and optionally waits for completion.");

        branch.AddCommand<AnalysesListCommand>("list")
            .WithDescription("Lists analysis history for a project.");

        branch.AddCommand<AnalysesLatestCommand>("latest")
            .WithDescription("Displays the latest analysis for a project.");

        branch.AddCommand<AnalysesGetCommand>("get")
            .WithDescription("Displays details of an analysis by project selector and analysis ID.");
    });

    config.AddBranch("admin", adminBranch =>
    {
        adminBranch.SetDescription("Administrative operations.");

        adminBranch.AddBranch("users", usersBranch =>
        {
            usersBranch.SetDescription("Manage users.");

            usersBranch.AddCommand<NetScope.Cli.Commands.Admin.Users.AdminUsersListCommand>("list")
                .WithDescription("Lists users with pagination.");

            usersBranch.AddCommand<NetScope.Cli.Commands.Admin.Users.AdminUsersGetCommand>("get")
                .WithDescription("Displays details of a user by ID.");

            usersBranch.AddCommand<NetScope.Cli.Commands.Admin.Users.AdminUsersUpdateCommand>("update")
                .WithDescription("Updates a user's username.");

            usersBranch.AddCommand<NetScope.Cli.Commands.Admin.Users.AdminUsersDeleteCommand>("delete")
                .WithDescription("Deletes a user by ID.");

            usersBranch.AddBranch("role", roleBranch =>
            {
                roleBranch.SetDescription("Manage user roles.");

                roleBranch.AddCommand<NetScope.Cli.Commands.Admin.Users.AdminUsersRoleSetCommand>("set")
                    .WithDescription("Assigns a role to a user.");
            });
        });

        adminBranch.AddBranch("projects", projectsBranch =>
        {
            projectsBranch.SetDescription("Administrative project operations.");

            projectsBranch.AddCommand<NetScope.Cli.Commands.Admin.Projects.AdminProjectsListCommand>("list")
                .WithDescription("Lists all projects or projects owned by a specific user.");
        });
    });
});

return await app.RunAsync(args);
