using System.Text;
using NetScope.Cli.Commands.Analyses;
using NetScope.Cli.Commands.Analyses.Results;
using NetScope.Cli.Commands.Auth;
using NetScope.Cli.Commands.Bot;
using NetScope.Cli.Commands.Commits;
using NetScope.Cli.Commands.Dashboard;
using NetScope.Cli.Commands.GitHub;
using NetScope.Cli.Commands.Projects;
using NetScope.Cli.Commands.Projects.Rules;
using NetScope.Cli.Commands.System;
using NetScope.Cli.Commands.System.Config;
using Spectre.Console.Cli;

var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
try { Console.OutputEncoding = utf8NoBom; } catch (IOException) { }
try { Console.InputEncoding = utf8NoBom; } catch (IOException) { }

var app = new CommandApp();

app.Configure(config =>
{
    config.SetApplicationName("netscope");
    config.SetApplicationVersion(
        typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "0.1.0");

    config.AddBranch("system", branch =>
    {
        branch.SetDescription("Системная информация и диагностика.");

        branch.AddCommand<HealthCommand>("health")
            .WithDescription("Проверяет доступность и состояние API.");

        branch.AddBranch("config", configBranch =>
        {
            configBranch.SetDescription("Управление конфигурацией CLI пользователя.");

            configBranch.AddCommand<ConfigPathCommand>("path")
                .WithDescription("Показывает путь к файлу конфигурации пользователя.");

            configBranch.AddCommand<ConfigListCommand>("list")
                .WithDescription("Выводит список настроек, сохранённых в файле конфигурации.");

            configBranch.AddCommand<ConfigGetCommand>("get")
                .WithDescription("Получает значение сохранённой настройки по ключу.");

            configBranch.AddCommand<ConfigSetCommand>("set")
                .WithDescription("Устанавливает значение настройки конфигурации.");

            configBranch.AddCommand<ConfigUnsetCommand>("unset")
                .WithDescription("Удаляет настройку из конфигурации.");
        });
    });

    config.AddBranch("auth", branch =>
    {
        branch.SetDescription("Аутентификация и управление сессией.");

        branch.AddCommand<RegisterCommand>("register")
            .WithDescription("Регистрирует новую учётную запись и выполняет вход.");

        branch.AddCommand<LoginCommand>("login")
            .WithDescription("Выполняет вход по имени пользователя и паролю.");

        branch.AddCommand<LogoutCommand>("logout")
            .WithDescription("Выполняет выход и очищает локальную сессию.");

        branch.AddCommand<StatusCommand>("status")
            .WithDescription("Проверяет текущий статус аутентификации.");

        branch.AddCommand<MeCommand>("me")
            .WithDescription("Показывает текущего аутентифицированного пользователя.");

        branch.AddBranch("username", usernameBranch =>
        {
            usernameBranch.SetDescription("Управление именем пользователя.");

            usernameBranch.AddCommand<UsernameUpdateCommand>("update")
                .WithDescription("Изменяет имя текущего пользователя.");
        });

        branch.AddBranch("password", passwordBranch =>
        {
            passwordBranch.SetDescription("Управление паролем.");

            passwordBranch.AddCommand<PasswordChangeCommand>("change")
                .WithDescription("Изменяет пароль текущего пользователя.");
        });
    });

    config.AddBranch("github", branch =>
    {
        branch.SetDescription("Управление интеграцией с GitHub.");

        branch.AddCommand<GitHubStatusCommand>("status")
            .WithDescription("Показывает текущий статус интеграции с GitHub.");

        branch.AddCommand<GitHubConnectCommand>("connect")
            .WithDescription(
                "Подключает Fine-grained PAT GitHub (вводится скрыто, в интерактивном режиме).\n" +
                "Создайте токен: https://github.com/settings/personal-access-tokens/new\n" +
                "Выберите Resource owner и 'Only select repositories'.\n" +
                "Необходимые разрешения: Contents (Read-only), Metadata (Read-only). Остальные разрешения не требуются.");

        branch.AddCommand<GitHubDisconnectCommand>("disconnect")
            .WithDescription("Отключает интеграцию с GitHub.");
    });

    config.AddBranch("bot", branch =>
    {
        branch.SetDescription("Управление интеграцией с Telegram-ботом.");

        branch.AddCommand<BotLinkCommand>("link")
            .WithDescription("Создаёт одноразовый токен и ссылку для привязки Telegram-бота.")
            .WithExample("bot", "link");

        branch.AddCommand<BotStatusCommand>("status")
            .WithDescription("Показывает текущее состояние привязки Telegram-бота.")
            .WithExample("bot", "status");

        branch.AddBranch("notifications", notificationsBranch =>
        {
            notificationsBranch.SetDescription("Управление уведомлениями Telegram-бота.");

            notificationsBranch.AddCommand<BotNotificationsEnableCommand>("enable")
                .WithDescription("Включает уведомления Telegram-бота.")
                .WithExample("bot", "notifications", "enable");

            notificationsBranch.AddCommand<BotNotificationsDisableCommand>("disable")
                .WithDescription("Отключает уведомления Telegram-бота.")
                .WithExample("bot", "notifications", "disable");
        });

        branch.AddCommand<BotUnlinkCommand>("unlink")
            .WithDescription("Отвязывает Telegram-бота от текущей учётной записи.")
            .WithExample("bot", "unlink", "--yes");
    });

    config.AddBranch("projects", branch =>
    {
        branch.SetDescription("Управление проектами пользователя и синхронизацией коммитов GitHub.");

        branch.AddCommand<ProjectsListCommand>("list")
            .WithDescription("Выводит список проектов, доступных текущему пользователю.");

        branch.AddCommand<ProjectsGetCommand>("get")
            .WithDescription("Показывает сведения о проекте по ID, точному имени или URL репозитория GitHub.");

        branch.AddCommand<ProjectsCreateCommand>("create")
            .WithDescription("Создаёт новый проект.");

        branch.AddCommand<ProjectsUpdateCommand>("update")
            .WithDescription("Обновляет существующий проект.");

        branch.AddCommand<ProjectsDeleteCommand>("delete")
            .WithDescription("Удаляет проект по ID, точному имени или URL репозитория GitHub.");

        branch.AddCommand<ProjectsSyncCommand>("sync")
            .WithDescription("Синхронизирует историю коммитов проекта с GitHub, используя PAT, сохранённый на сервере.");

        branch.AddBranch("rules", rulesBranch =>
        {
            rulesBranch.SetDescription("Управление правилами анализа проекта.");

            rulesBranch.AddCommand<ProjectRulesListCommand>("list")
                .WithDescription("Выводит список правил анализа проекта.");

            rulesBranch.AddCommand<ProjectRulesGetCommand>("get")
                .WithDescription("Показывает правило анализа по селектору проекта и ID правила.");

            rulesBranch.AddCommand<ProjectRulesEnableCommand>("enable")
                .WithDescription("Включает правило анализа.");

            rulesBranch.AddCommand<ProjectRulesDisableCommand>("disable")
                .WithDescription("Отключает правило анализа.");

            rulesBranch.AddCommand<ProjectRulesConfigureCommand>("configure")
                .WithDescription("Настраивает критичность и JSON-параметры правила анализа в проекте.");
        });
    });

    config.AddBranch("commits", branch =>
    {
        branch.SetDescription("Управление коммитами проекта.");

        branch.AddCommand<CommitsListCommand>("list")
            .WithDescription("Выводит список коммитов проекта.");

        branch.AddCommand<CommitsGetCommand>("get")
            .WithDescription("Показывает сведения о коммите по селектору проекта и коммита.");

        branch.AddCommand<CommitsCreateCommand>("create")
            .WithDescription("Создаёт запись нового коммита для проекта.");
    });

    config.AddCommand<DashboardCommand>("dashboard")
        .WithDescription("Показывает сводную панель (проекты, анализы, критичность замечаний).")
        .WithExample("dashboard")
        .WithExample("dashboard", "--all", "--output", "json");

    config.AddBranch("analyses", branch =>
    {
        branch.SetDescription("Управление анализами проекта.");

        branch.AddCommand<AnalysesRunCommand>("run")
            .WithDescription("Запускает анализ проекта и при необходимости ожидает его завершения.");

        branch.AddCommand<AnalysesListCommand>("list")
            .WithDescription("Выводит историю анализов проекта.");

        branch.AddCommand<AnalysesListAllCommand>("list-all")
            .WithDescription("Выводит глобальный список анализов с фильтрацией и пагинацией.")
            .WithExample("analyses", "list-all", "--status", "Completed", "--page", "1", "--page-size", "20")
            .WithExample("analyses", "list-all", "--project", "5", "--all");

        branch.AddCommand<AnalysesLatestCommand>("latest")
            .WithDescription("Показывает последний анализ проекта.");

        branch.AddCommand<AnalysesCompareCommand>("compare")
            .WithDescription("Сравнивает два завершённых анализа проекта (или анализ с предыдущим / два коммита).")
            .WithExample("analyses", "compare", "1", "--base", "10", "--target", "12")
            .WithExample("analyses", "compare", "1", "--target", "12", "--show-unchanged")
            .WithExample("analyses", "compare", "1", "--base-commit", "abc1234", "--target-commit", "def5678");

        branch.AddCommand<AnalysesGetCommand>("get")
            .WithDescription("Показывает сведения об анализе по селектору проекта и ID анализа.");

        branch.AddCommand<AnalysesGetByIdCommand>("get-by-id")
            .WithDescription("Показывает любой анализ по его ID без указания проекта.");

        branch.AddCommand<AnalysesDeleteCommand>("delete")
            .WithDescription("Удаляет завершённый или ошибочный анализ проекта.")
            .WithExample("analyses", "delete", "1", "42", "--yes");

        branch.AddCommand<AnalysesDeleteByIdCommand>("delete-by-id")
            .WithDescription("Удаляет завершённый или ошибочный анализ по его ID без указания проекта.")
            .WithExample("analyses", "delete-by-id", "42", "--yes");

        branch.AddCommand<AnalysesClearFailedCommand>("clear-failed")
            .WithDescription("Удаляет все ошибочные (Failed) анализы проекта.")
            .WithExample("analyses", "clear-failed", "1", "--yes");

        branch.AddCommand<AnalysesExportCommand>("export")
            .WithDescription("Экспортирует замечания анализа в JSON (совместимый с NetScope Desktop).")
            .WithExample("analyses", "export", "42", "--group", "by-file", "--out", "findings.json")
            .WithExample("analyses", "export", "42", "--severity", "Critical,Error", "--no-meta", "--compact");

        branch.AddBranch("results", resultsBranch =>
        {
            resultsBranch.SetDescription("Управление результатами анализа.");

            resultsBranch.AddCommand<AnalysesResultsGetCommand>("get")
                .WithDescription("Показывает результат анализа по его ID.");

            resultsBranch.AddCommand<AnalysesResultsQueryCommand>("query")
                .WithDescription(
                    "Получает результаты анализа с фильтрацией, сортировкой и пагинацией на стороне сервера.\n" +
                    "Фильтры, сортировка и пагинация передаются в теле запроса: --severity, --sort-by, --sort-order, --page, --page-size.");
        });
    });

    config.AddBranch("admin", adminBranch =>
    {
        adminBranch.SetDescription("Административные операции.");

        adminBranch.AddBranch("users", usersBranch =>
        {
            usersBranch.SetDescription("Управление пользователями.");

            usersBranch.AddCommand<NetScope.Cli.Commands.Admin.Users.AdminUsersListCommand>("list")
                .WithDescription("Выводит список пользователей с пагинацией.");

            usersBranch.AddCommand<NetScope.Cli.Commands.Admin.Users.AdminUsersGetCommand>("get")
                .WithDescription("Показывает сведения о пользователе по ID.");

            usersBranch.AddCommand<NetScope.Cli.Commands.Admin.Users.AdminUsersUpdateCommand>("update")
                .WithDescription("Изменяет имя пользователя.");

            usersBranch.AddCommand<NetScope.Cli.Commands.Admin.Users.AdminUsersDeleteCommand>("delete")
                .WithDescription("Удаляет пользователя по ID.");

            usersBranch.AddBranch("role", roleBranch =>
            {
                roleBranch.SetDescription("Управление ролями пользователей.");

                roleBranch.AddCommand<NetScope.Cli.Commands.Admin.Users.AdminUsersRoleSetCommand>("set")
                    .WithDescription("Назначает роль пользователю.");
            });
        });

        adminBranch.AddBranch("projects", projectsBranch =>
        {
            projectsBranch.SetDescription("Административные операции с проектами.");

            projectsBranch.AddCommand<NetScope.Cli.Commands.Admin.Projects.AdminProjectsListCommand>("list")
                .WithDescription("Выводит все проекты или проекты конкретного пользователя.");
        });
    });

    config.AddBranch("rules", rulesBranch =>
    {
        rulesBranch.SetDescription("Просмотр глобального каталога правил анализа.");

        rulesBranch.AddCommand<NetScope.Cli.Commands.Rules.RulesGetCommand>("get")
            .WithDescription("Возвращает глобальное правило анализа по ID.")
            .WithExample("rules", "get", "1");
    });
});

return await app.RunAsync(args);
