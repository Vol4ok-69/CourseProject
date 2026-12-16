# Руководство по архитектуре и реализации NetScope (Backend + CLI + Telegram Bot)

Документ описывает фактическую архитектуру и реализацию серверной части (**Backend**), базы данных (**PostgreSQL**), системы статических анализаторов, изолированного контейнера **DatabaseAnalyzer.Runner**, консольного клиента **NetScope CLI** и клиента **Telegram-бота (`clients/Bot`)** по состоянию репозитория `CourseProject`.

> **Примечание об объёме:** Desktop-приложение (`clients/Desktop`) остаётся за рамками данного руководства.

---

## Содержание

1. [Общие сведения о системе](#1-общие-сведения-о-системе)
2. [Структура решения](#2-структура-решения)
3. [Архитектура Backend](#3-архитектура-backend)
   - [Controllers](#controllers)
   - [Services](#services)
   - [Repositories и доступ к данным](#repositories-и-доступ-к-данным)
4. [База данных PostgreSQL](#4-база-данных-postgresql)
5. [Система анализаторов](#5-система-анализаторов)
6. [Изоляция DatabaseAnalyzer.Runner](#6-изоляция-databaseanalyzerrunner)
7. [REST API](#7-rest-api)
8. [Архитектура CLI](#8-архитектура-cli)
9. [Взаимодействие CLI и Backend](#9-взаимодействие-cli-и-backend)
10. [Безопасность](#10-безопасность)
11. [Тестирование](#11-тестирование)
12. [Сборка и запуск](#12-сборка-и-запуск)
13. [Итоговая схема архитектуры](#13-итоговая-схема-архитектуры)

---

## 1. Общие сведения о системе

**NetScope** — модульная система статического анализа исходного кода C# (.NET 10) и схем реляционных баз данных Entity Framework Core. Система автоматизирует проверку качества кода, безопасности и архитектуры БД для репозиториев, размещённых на GitHub.

### Основные пользовательские сценарии
- Регистрация и аутентификация пользователей (JWT Bearer).
- Подключение интеграции с GitHub (сохранение зашифрованного Fine-grained PAT).
- Создание проектов и синхронизация истории коммитов с GitHub.
- Запуск статического анализа для последнего или выбранного коммита.
- Ожидание завершения анализа и просмотр выявленных нарушений с фильтрацией и сортировкой.
- Управление правилами анализа на уровне проекта (включение/отключение конкретных правил).
- Административное управление пользователями, ролями и проектами.

### Технологический стек
- **Платформа:** .NET 10 (C# 13/14)
- **Веб-фреймворк:** ASP.NET Core Web API
- **СУБД и ORM:** PostgreSQL 17, Entity Framework Core 10 (`Npgsql.EntityFrameworkCore.PostgreSQL`)
- **Статический анализ:** Microsoft.CodeAnalysis.CSharp (Roslyn)
- **Консольный клиент:** `clients/Cli` на базе `Spectre.Console.Cli`
- **Контейнеризация и изоляция:** Docker Engine, Docker Compose, Docker-outside-of-Docker (DooD) для `DatabaseAnalyzer.Runner`
- **Безопасность:** JWT Bearer (HMAC-SHA256), BCrypt (`BCrypt.Net-Next`), AES-256-GCM

### Границы ответственности Backend и CLI
Система построена по принципу **Backend-first**:
- **Backend** отвечает за хранение данных в PostgreSQL, аутентификацию и авторизацию, интеграцию с GitHub, разрешение строковых селекторов проектов и коммитов, управление очередью анализов, запуск анализаторов и фильтрацию результатов.
- **CLI** является тонким HTTP-клиентом: разбирает аргументы командной строки, кодирует строковые селекторы, отправляет HTTP-запросы к REST API, хранит JWT-токен в системном хранилище и форматирует ответы для пользователя или CI/CD (таблицы / текст / JSON).

```mermaid
flowchart LR
    User["Пользователь / CI"] --> CLI["NetScope CLI (clients/Cli)"]
    CLI -->|"HTTP REST API (JSON + JWT)"| API["Backend API (src/Backend/Api)"]
    API --> PG[("PostgreSQL 17")]
    API -->|"GitHub REST API / Archive"| GH["GitHub"]
    API -->|"In-process Roslyn"| Analyzers["CSharp / Sql / Security / EF Extractor"]
    API -->|"Docker CLI (/var/run/docker.sock)"| Runner["DatabaseAnalyzer.Runner (Docker)"]
```

---

## 2. Структура решения

Актуальная структура решения описана в файле [`CourseProject.slnx`](CourseProject.slnx):

- **`clients/Cli/NetScope.Cli.csproj`** — консольный клиент `netscope`.
- **`clients/Bot/NetScope.Bot.csproj`** — клиент Telegram-бота (`.NET 10` / `Telegram.Bot`, long polling и `BotOutboxWorker`).
- **`src/Backend/`** — серверная часть (Clean/Layered Architecture):
  - `Domain/Domain.csproj` — доменные сущности, перечисления и базовые правила.
  - `Application/Application.csproj` — прикладные сервисы, DTO, интерфейсы репозиториев и контракты анализаторов (`IAnalyzer`).
  - `Infrastructure/Infrastructure.csproj` — `AppDbContext`, миграции EF Core, реализации репозиториев, GitHub-клиент, шифрование токенов, очистка рабочих каталогов.
  - `Api/Api.csproj` — HTTP-контроллеры, DI-композиция, фоновые воркеры очереди, OpenAPI/Swagger, Health Checks.
- **`src/Analyzers/`** — модули статического анализа:
  - `CSharp/CSharpAnalyzer.csproj` — анализ размера классов и методов (`CSHARP001`, `CSHARP002`).
  - `Sql/SqlAnalyzer.csproj` — анализ SQL-инъекций и `SELECT *` (`SQL001`, `SQL002`).
  - `Security/SecurityAnalyzer.csproj` — аудит секретов, CORS и небезопасных конфигураций (`SEC001`–`SEC005`).
  - `Database/DatabaseAnalyzer.csproj` — извлечение метаданных EF Core через Roslyn и оркестрация Docker-раннера.
  - `Database.Runner/Database.Runner.csproj` — автономный процесс проверки правил `DB01`–`DB05` внутри изолированного контейнера.
- **`tests/`** — 8 тестовых проектов xUnit:
  - `Backend.Tests`, `CSharpAnalyzer.Tests`, `SqlAnalyzer.Tests`, `SecurityAnalyzer.Tests`, `DatabaseAnalyzer.Tests`, `DatabaseAnalyzer.Runner.Tests`, `NetScope.Bot.Tests`, `NetScope.Cli.Tests`.
- **`infrastructure/`** и **`installers/`** — Dockerfile'ы, `docker-compose.yml` и кроссплатформенные скрипты установки/удаления CLI.

---

## 3. Архитектура Backend

### Controllers

Контроллеры расположены в `src/Backend/Api/Controllers/` и отвечают за приём HTTP-запросов, валидацию входных параметров, проверку прав доступа (`[Authorize]`, `User.FindFirstValue(ClaimTypes.NameIdentifier)`, `User.IsInRole("Admin")`) и возврат стандартизированных ответов (`200 OK`, `201 Created`, `202 Accepted`, `204 No Content`, `ProblemDetails`).

Ниже приведена полная сводная таблица всех 12 контроллеров и их 52 endpoints (41 JWT + 11 `BotApiKey`):

| Контроллер | Маршрут (Route) | HTTP-метод | Endpoint | Назначение | Входной DTO / параметры | Выходной DTO / ответ | Вызываемый сервис | Авторизация и доступ |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| `AuthController` | `api/auth` | `POST` | `register` | Регистрация пользователя | `RegisterDto` | `AuthResponseDto` (200) | `AuthService` | Анонимно |
| `AuthController` | `api/auth` | `POST` | `login` | Вход в систему | `LoginDto` | `AuthResponseDto` (200) | `AuthService` | Анонимно |
| `AuthController` | `api/auth` | `GET` | `me` | Профиль текущего пользователя | — | `UserDto` (200) | `UserService` | `[Authorize]` |
| `AuthController` | `api/auth` | `PUT` | `me/username` | Смена имени пользователя | `ChangeUsernameDto` | `AuthResponseDto` (200) | `UserService` | `[Authorize]` |
| `AuthController` | `api/auth` | `PUT` | `me/password` | Смена пароля | `ChangePasswordDto` | `AuthResponseDto` (200) | `UserService` | `[Authorize]` |
| `AuthController` | `api/auth` | `GET` | `me/github` | Статус интеграции GitHub | — | `GitHubIntegrationStatusDto` | `IGitHubCredentialService` | `[Authorize]` |
| `AuthController` | `api/auth` | `PUT` | `me/github` | Сохранение GitHub PAT | `GitHubTokenRequestDto` | `GitHubIntegrationStatusDto` | `IGitHubCredentialService` | `[Authorize]` |
| `AuthController` | `api/auth` | `DELETE` | `me/github` | Отключение GitHub PAT | — | `GitHubIntegrationStatusDto` (200) | `IGitHubCredentialService` | `[Authorize]` |
| `ProjectsController` | `api/projects` | `GET` | `/` | Список проектов с пагинацией | `page`, `pageSize` | `PagedResultDto<ProjectDto>` | `ProjectService` | `[Authorize]` (Admin видит все) |
| `ProjectsController` | `api/projects` | `GET` | `{projectSelector}` | Получение проекта по селектору | `projectSelector` | `ProjectDto` | `ProjectService` | `[Authorize]` (владелец/Admin) |
| `ProjectsController` | `api/projects` | `GET` | `owner/{ownerId:int}` | Проекты владельца с пагинацией | `ownerId`, `page`, `pageSize` | `PagedResultDto<ProjectDto>` | `ProjectService` | `[Authorize]` (владелец/Admin) |
| `ProjectsController` | `api/projects` | `POST` | `/` | Создание проекта | `CreateProjectDto` | `ProjectDto` (201) | `ProjectService` | `[Authorize]` |
| `ProjectsController` | `api/projects` | `PUT` | `{projectSelector}` | Обновление проекта | `projectSelector`, `UpdateProjectDto` | `ProjectDto` (200) | `ProjectService` | `[Authorize]` (владелец/Admin) |
| `ProjectsController` | `api/projects` | `DELETE` | `{projectSelector}` | Удаление проекта | `projectSelector` | 204 No Content | `ProjectService` | `[Authorize]` (владелец/Admin) |
| `ProjectsController` | `api/projects` | `POST` | `{projectSelector}/github/sync` | Синхронизация коммитов с GitHub | `projectSelector` | `GitHubSyncResultDto` | `ProjectService`, `IGitHubSyncCoordinator` | `[Authorize]` (владелец/Admin) |
| `CommitsController` | `api/projects/{projectSelector}/commits` | `GET` | `/` | Список коммитов проекта | `projectSelector`, `page`, `pageSize` | `PagedResultDto<CommitDto>` | `ProjectService`, `CommitService` | `[Authorize]` (владелец/Admin) |
| `CommitsController` | `api/projects/{projectSelector}/commits` | `GET` | `{commitSelector}` | Получение коммита по селектору | `projectSelector`, `commitSelector` | `CommitDto` | `ProjectService`, `CommitService` | `[Authorize]` (владелец/Admin) |
| `CommitsController` | `api/projects/{projectSelector}/commits` | `POST` | `/` | Регистрация коммита | `projectSelector`, `CreateCommitDto` | `CommitDto` (201) | `ProjectService`, `CommitService` | `[Authorize]` (владелец/Admin) |
| `ProjectAnalysesController` | `api/projects/{projectSelector}/analyses` | `GET` | `/` | История анализов проекта | `projectSelector`, `page`, `pageSize` | `PagedResultDto<AnalysisSummaryDto>` | `ProjectService`, `AnalysisService` | `[Authorize]` (владелец/Admin) |
| `ProjectAnalysesController` | `api/projects/{projectSelector}/analyses` | `GET` | `latest` | Последний анализ проекта | `projectSelector` | `AnalysisDto` | `ProjectService`, `AnalysisService` | `[Authorize]` (владелец/Admin) |
| `ProjectAnalysesController` | `api/projects/{projectSelector}/analyses` | `GET` | `{analysisId:int}` | Анализ проекта по ID | `projectSelector`, `analysisId` | `AnalysisDto` | `ProjectService`, `AnalysisService` | `[Authorize]` (владелец/Admin) |
| `ProjectAnalysesController` | `api/projects/{projectSelector}/analyses` | `POST` | `/` | Запуск анализа проекта/коммита | `projectSelector`, `CreateProjectAnalysisDto` | `AnalysisDto` (202) | `ProjectService`, `CommitService`, `AnalysisService` | `[Authorize]` (владелец/Admin) |
| `AnalysesController` | `api/projects/{projectSelector}/commits/{commitSelector}/analyses` | `POST` | `/` | Запуск анализа конкретного коммита | `projectSelector`, `commitSelector` | `AnalysisDto` (202) | `ProjectService`, `CommitService`, `AnalysisService` | `[Authorize]` (владелец/Admin) |
| `AnalysesController` | `api/projects/{projectSelector}/commits/{commitSelector}/analyses` | `GET` | `/` | История анализов коммита | `projectSelector`, `commitSelector`, `page`, `pageSize` | `PagedResultDto<AnalysisSummaryDto>` | `ProjectService`, `CommitService`, `AnalysisService` | `[Authorize]` (владелец/Admin) |
| `AnalysesController` | `api/projects/{projectSelector}/commits/{commitSelector}/analyses` | `GET` | `{analysisId:int}` | Анализ коммита по ID | `projectSelector`, `commitSelector`, `analysisId` | `AnalysisDto` | `ProjectService`, `CommitService`, `AnalysisService` | `[Authorize]` (владелец/Admin) |
| `GlobalAnalysesController` | `api/analyses/{analysisId:int}` | `GET` | `/` | Получение анализа по ID | `analysisId` | `AnalysisDto` | `AnalysisService` | `[Authorize]` (владелец/Admin) |
| `GlobalAnalysesController` | `api/analysis-results/{resultId:int}` | `GET` | `/` | Получение результата анализа по ID | `resultId` | `AnalysisResultDto` | `AnalysisService` | `[Authorize]` (владелец/Admin) |
| `GlobalAnalysesController` | `api/analyses/{analysisId:int}/results` | `QUERY` | `/` | Фильтрация/сортировка результатов | `analysisId`, `AnalysisResultsQueryDto` | `PagedResultDto<AnalysisResultDto>` | `AnalysisService` | `[Authorize]` (владелец/Admin) |
| `ProjectRulesController` | `api/projects/{projectSelector}/rules` | `GET` | `/` | Правила проекта | `projectSelector` | `IReadOnlyList<ProjectRuleDto>` | `ProjectService`, `ProjectRuleService` | `[Authorize]` (владелец/Admin) |
| `ProjectRulesController` | `api/projects/{projectSelector}/rules` | `GET` | `{ruleId:int}` | Правило проекта по ID | `projectSelector`, `ruleId` | `ProjectRuleDto` | `ProjectService`, `ProjectRuleService` | `[Authorize]` (владелец/Admin) |
| `ProjectRulesController` | `~/api/rules/{ruleId:int}` | `GET` | `/` | Глобальное правило по ID | `ruleId` | `AnalysisRuleDto` | `ProjectRuleService` | `[Authorize]` |
| `ProjectRulesController` | `api/projects/{projectSelector}/rules` | `PUT` | `{ruleId:int}` | Включение/отключение правила | `projectSelector`, `ruleId`, `UpdateProjectRuleDto` | `ProjectRuleDto` | `ProjectService`, `ProjectRuleService` | `[Authorize]` (владелец/Admin) |
| `AdminUsersController` | `api/admin/users` | `GET` | `/` | Список пользователей | `page`, `pageSize` | `PagedResultDto<UserDto>` | `UserService` | `[Authorize(Roles = "Admin")]` |
| `AdminUsersController` | `api/admin/users` | `GET` | `{id:int}` | Пользователь по ID | `id` | `UserDto` | `UserService` | `[Authorize(Roles = "Admin")]` |
| `AdminUsersController` | `api/admin/users` | `PUT` | `{id:int}` | Изменение имени пользователя | `id`, `UpdateUserDto` | `UserDto` | `UserService` | `[Authorize(Roles = "Admin")]` |
| `AdminUsersController` | `api/admin/users` | `PUT` | `{id:int}/role` | Изменение роли пользователя | `id`, `UpdateUserRoleDto` | `UserDto` | `UserService` | `[Authorize(Roles = "Admin")]` |
| `AdminUsersController` | `api/admin/users` | `DELETE` | `{id:int}` | Удаление пользователя | `id` | 204 No Content | `UserService` | `[Authorize(Roles = "Admin")]` |
| `BotAccountController` | `api/auth/me/bot` | `POST` | `link-token` | Создание одноразового токена привязки | — | `BotLinkTokenResponseDto` (201) | `BotIntegrationService` | `[Authorize]` |
| `BotAccountController` | `api/auth/me/bot` | `GET` | `/` | Статус привязки Bot-аккаунта | — | `BotAccountStatusDto` (200) | `BotIntegrationService` | `[Authorize]` |
| `BotAccountController` | `api/auth/me/bot` | `PUT` | `notifications` | Включение/отключение уведомлений | `UpdateBotNotificationsDto` | `BotAccountStatusDto` (200) | `BotIntegrationService` | `[Authorize]` |
| `BotAccountController` | `api/auth/me/bot` | `DELETE` | `/` | Отвязка Bot-аккаунта | — | 204 No Content | `BotIntegrationService` | `[Authorize]` |
| `BotLinkController` | `api/integrations/bot/link` | `POST` | `/` | Погашение токена привязки | `RedeemBotLinkTokenDto` | `BotAccountStatusDto` (200) | `BotIntegrationService` | `BotPolicy` (`BotApiKey`) |
| `BotLinkController` | `api/integrations/bot/link` | `DELETE` | `/` | Отвязка со стороны Bot | `X-NetScope-Bot-User-Id` | 204 No Content | `BotIntegrationService` | `BotPolicy` + `BotUserId` |
| `BotIntegrationController` | `api/integrations/bot` | `GET` | `projects` | Список проектов пользователя | `page`, `pageSize` | `PagedResultDto<ProjectDto>` | `BotAccessService`, `ProjectService` | `BotPolicy` + `BotUserId` |
| `BotIntegrationController` | `api/integrations/bot` | `GET` | `projects/{projectSelector}` | Получение проекта | `projectSelector` | `ProjectDto` | `BotAccessService`, `ProjectService` | `BotPolicy` + `BotUserId` |
| `BotIntegrationController` | `api/integrations/bot` | `GET` | `projects/{projectSelector}/analyses` | История анализов проекта | `projectSelector`, `page`, `pageSize` | `PagedResultDto<AnalysisSummaryDto>` | `BotAccessService`, `ProjectService`, `AnalysisService` | `BotPolicy` + `BotUserId` |
| `BotIntegrationController` | `api/integrations/bot` | `GET` | `projects/{projectSelector}/analyses/latest` | Последний анализ | `projectSelector` | `AnalysisDto` | `BotAccessService`, `ProjectService`, `AnalysisService` | `BotPolicy` + `BotUserId` |
| `BotIntegrationController` | `api/integrations/bot` | `GET` | `projects/{projectSelector}/analyses/{analysisId:int}` | Анализ по ID | `projectSelector`, `analysisId` | `AnalysisDto` | `BotAccessService`, `ProjectService`, `AnalysisService` | `BotPolicy` + `BotUserId` |
| `BotIntegrationController` | `api/integrations/bot` | `POST` | `projects/{projectSelector}/analyses` | Запуск анализа | `projectSelector`, `CreateProjectAnalysisDto` | `AnalysisDto` (202) | `BotAccessService`, `ProjectService`, `CommitService`, `AnalysisService` | `BotPolicy` + `BotUserId` |
| `BotNotificationsController` | `api/integrations/bot/notifications` | `POST` | `claim` | Атомарный захват пакета уведомлений | `ClaimBotNotificationsDto` | `ClaimBotNotificationsResponseDto` (200) | `BotOutboxService` | `BotPolicy` (`BotApiKey`) |
| `BotNotificationsController` | `api/integrations/bot/notifications` | `POST` | `{notificationId:int}/ack` | Подтверждение доставки | `AckBotNotificationDto` | 204 No Content | `BotOutboxService` | `BotPolicy` (`BotApiKey`) |
| `BotNotificationsController` | `api/integrations/bot/notifications` | `POST` | `{notificationId:int}/retry` | Регистрация ошибки доставки | `RetryBotNotificationDto` | 204 No Content | `BotOutboxService` | `BotPolicy` (`BotApiKey`) |

Дополнительно в [`src/Backend/Api/Program.cs`](src/Backend/Api/Program.cs) настроена конечная точка `GET /health` для проверки готовности API и PostgreSQL.

Контроллеры не содержат бизнес-логики: они извлекают `userId` и `isAdmin` из JWT-клеймов (`ClaimTypes.NameIdentifier`, `ClaimTypes.Role`), разрешают строковые селекторы через `ProjectService.ResolveProjectAsync` / `CommitService.ResolveCommitAsync` (при ошибке или неоднозначности возвращают `ApiProblemDetails.FromResolution`), и делегируют выполнение соответствующему сервису.

Пример реального метода контроллера (`src/Backend/Api/Controllers/ProjectAnalysesController.cs`, строки 42–66):

```csharp
[HttpGet]
public async Task<ActionResult<PagedResultDto<AnalysisSummaryDto>>> GetByProjectId(
    string projectSelector,
    [FromQuery] int page = 1,
    [FromQuery] int pageSize = 20,
    CancellationToken cancellationToken = default)
{
    var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
    if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
        return Unauthorized();

    var isAdmin = User.IsInRole("Admin");
    var projectResolution = await projectService.ResolveProjectAsync(projectSelector, userId, isAdmin, cancellationToken);
    if (!projectResolution.IsSuccess)
        return ApiProblemDetails.FromResolution(this, projectResolution);

    var projectId = projectResolution.Value!.Id;
    var actualPageSize = Math.Min(pageSize, 100);
    var (analyses, totalCount) = await analysisService.GetByProjectIdAsync(projectId, page, actualPageSize, cancellationToken);
    // Маппинг в PagedResultDto<AnalysisSummaryDto>
}
```

### Services

Сервисный слой находится в `src/Backend/Application/Services/` и инкапсулирует бизнес-логику:
- **`ProjectService`** — CRUD проектов, пагинация, а также разрешение строковых селекторов (`ResolveProjectAsync`: ID, точное имя проекта или URL репозитория, с учётом владельца и возвратом `409 Conflict` при неоднозначности).
- **`GitHubSyncService`** — инкрементальная синхронизация коммитов с GitHub API с поддержкой чекпоинтов (`LastSyncedCommitHash`, `LastSyncedBranch` и др.) и классификации истории (`GitHubHistoryClassifier`).
- **`CommitService`** — регистрация коммитов (включая SHA-1 и SHA-256), разрешение селектора коммита (`ResolveCommitAsync`: ID, полный/короткий хеш, сообщение коммита).
- **`AnalysisService`** — постановка анализа в очередь PostgreSQL, выбор последнего коммита при отсутствии явного указания, выполнение всех зарегистрированных `IAnalyzer`, сохранение `AnalysisResult` и управление повторными попытками (`AnalysisRetryPolicy`).
- **`ProjectRuleService`** — получение правил проекта, включение/отключение правил (`ProjectRuleSetting`) и получение глобального правила по ID.
- **`AuthService` / `UserService`** — регистрация, вход, выдача JWT, смена имени и пароля, управление ролями с защитой последнего администратора (`LastAdminProtectionException`).
- **`BotIntegrationService`** — выпуск и атомарное погашение одноразовых токенов привязки, статус, настройка уведомлений и отвязка (`UnlinkAsync`, `UnlinkByBotUserIdAsync`).
- **`BotAccessService`** — разрешение заголовка `X-NetScope-Bot-User-Id` в актуальный контекст пользователя (`BotUserContext`) на каждом запросе.
- **`BotOutboxService`** — конкурентный захват уведомлений (`FOR UPDATE SKIP LOCKED`), выдача `ClaimToken` и аренды, подтверждение (`ack`) и экспоненциальный `retry`.

### Repositories и доступ к данным

В проекте используется **Repository Pattern**:
- Контракты определены в `src/Backend/Application/Interfaces/Repositories/` (`IUserRepository`, `IProjectRepository`, `ICommitRepository`, `IAnalysisRepository`, `IProjectRuleRepository`, `IRoleRepository`, `IBotAccountRepository`, `IBotLinkTokenRepository`, `IBotNotificationRepository`).
- Реализации находятся в `src/Backend/Infrastructure/Repository/` и работают через `AppDbContext` (Entity Framework Core 10 + Npgsql).
- Регистрация зависимостей выполняется в `src/Backend/Api/Program.cs` с временем жизни `Scoped`.
- Для координации распределённой очереди анализов используются транзакции и PostgreSQL Advisory Locks (`pg_try_advisory_lock`) с механизмом аренды (`LeaseExpiration`, `ExecutionToken`).

---

## 4. База данных PostgreSQL

Схема базы данных управляется через EF Core Migrations (`src/Backend/Infrastructure/Data/Migrations/`) и настроена в `AppDbContext` (`src/Backend/Infrastructure/Data/AppDbContext.cs`). Все идентификаторы таблиц и столбцов оформлены в `PascalCase`.

### Основные таблицы
- **`Roles`** — роли пользователей (`Admin`, `User`).
- **`Users`** — учётные записи, BCrypt-хэш пароля, внешний ключ `RoleId`, зашифрованный GitHub PAT (`EncryptedGitHubToken`), `GitHubUsername`.
- **`Projects`** — проекты пользователей (`Name`, `RepoUrl`, `OwnerId`, поля чекпоинта синхронизации `LastSyncedAt`, `LastSyncedBranch`, `LastSyncedCommitHash` и др.).
- **`Commits`** — коммиты проекта (`ProjectId`, `CommitHash`, `CommitDate`, `IsVerified`, `ParentHashes`).
- **`Analyses`** — сессии анализа (`CommitId`, `Status`, `CreatedAt`, `StartedAt`, `CompletedAt`, `LeaseExpiration`, `ExecutionToken`, `AttemptCount`, `MaxAttempts`, `NextAttemptAt`, `ErrorMessage`).
- **`AnalysisResults`** — найденные замечания (`AnalysisId`, `FilePath`, `LineNumber`, `Rule`, `Message`, `Severity`, `Recommendation`, `AnalyzerType`).
- **`AnalysisRules`** и **`ProjectRuleSettings`** — глобальный каталог правил и переопределения активности правил на уровне проекта.
- **`BotAccounts`**, **`BotLinkTokens`**, **`BotNotificationOutbox`** — привязки Telegram-бота (1:1), SHA-256 хеши одноразовых токенов и очередь уведомлений Outbox (`jsonb` Payload, `ClaimToken`, `LockedUntil`).
- **Справочники (Lookups):** `AnalysisStatuses`, `Severities`, `AnalyzerTypes`.

```mermaid
erDiagram
    Roles ||--o{ Users : "has"
    Users ||--o{ Projects : "owns"
    Users ||--o| BotAccounts : "links"
    Users ||--o{ BotLinkTokens : "creates"
    Users ||--o{ BotNotificationOutbox : "receives"
    BotAccounts ||--o{ BotNotificationOutbox : "targets"
    Projects ||--o{ Commits : "contains"
    Projects ||--o{ ProjectRuleSettings : "configures"
    AnalysisRules ||--o{ ProjectRuleSettings : "referenced_by"
    Commits ||--o{ Analyses : "produces"
    Analyses ||--o{ AnalysisResults : "includes"
```

---

## 5. Система анализаторов

Все анализаторы реализуют единый интерфейс `IAnalyzer` (`src/Backend/Application/Analyzers/IAnalyzer.cs`):
- **`CSharpAnalyzer`** (`src/Analyzers/CSharp/`) — обход синтаксических деревьев C# (Roslyn AST) без компиляции. Правила: `CSHARP001` (класс > 500 строк), `CSHARP002` (метод > 50 строк).
- **`SqlAnalyzer`** (`src/Analyzers/Sql/`) — анализ C# AST на небезопасную конкатенацию/интерполяцию в `FromSqlRaw`/`ExecuteSqlRaw` (`SQL001`) и использование `SELECT *` (`SQL002`).
- **`SecurityAnalyzer`** (`src/Analyzers/Security/`) — поиск открытых секретов/токенов, небезопасных настроек CORS и `ServicePointManager` (`SEC001`–`SEC005`).
- **`DatabaseAnalyzer`** (`src/Analyzers/Database/`) — статическое извлечение метаданных EF Core из C# AST (`RoslynMetadataExtractor`, `FluentApiParser`, `DataAnnotationParser`) с последующей передачей в изолированный Docker-контейнер `DatabaseAnalyzer.Runner` для проверки правил `DB01`–`DB05`.

---

## 6. Изоляция DatabaseAnalyzer.Runner

Чтобы исключить выполнение недоверенного кода (MSBuild-таргетов или `Assembly.LoadFrom`) в процессе Backend, анализ моделей EF Core разделён на два этапа:
1. В процессе Backend `RoslynMetadataExtractor` извлекает метаданные моделей из C# AST и сериализует их в JSON (`/exchange/in/input.json`).
2. `DatabaseContainerRunner` (`src/Analyzers/Database/Runner/DatabaseContainerRunner.cs`) через `DockerCliProcessAdapter` запускает контейнер `netscope-database-analyzer:latest` со строгими ограничениями:
   - `--network none` (полная сетевая изоляция);
   - `--user 10001:10001` (непривилегированный пользователь `appuser`);
   - `--read-only` и `--tmpfs /tmp:rw,noexec,nosuid,size=64m`;
   - `--cap-drop ALL`, `--security-opt no-new-privileges`;
   - `--cpus 1.0`, `--memory 512m`, `--pids-limit 64` (в тестах также проверяется передача лимитов);
   - таймаут выполнения 60 секунд с принудительным `docker kill` / `docker rm -f`.
3. Контейнер записывает результат проверки правил `DB01`–`DB05` в `/exchange/out/output.json`, который Backend считывает и преобразует в `AnalyzerFinding`.

```mermaid
sequenceDiagram
    participant B as Backend (AnalysisService)
    participant R as RoslynMetadataExtractor
    participant D as DockerCliProcessAdapter
    participant C as Container (Database.Runner)

    B->>R: Извлечь метаданные EF Core из AST
    R-->>B: DatabaseAnalyzerInputDocument
    B->>B: Записать input.json в том обмена
    B->>D: Запустить docker run (--network none, --read-only, ...)
    D->>C: Старт контейнера
    C->>C: Проверка правил DB01-DB05
    C-->>D: Запись output.json и завершение
    D-->>B: Код возврата 0
    B->>B: Чтение output.json и маппинг в AnalyzerFinding
```

---

## 7. REST API

Публичный REST API описан в OpenAPI-спецификации (`swagger.json` / `/swagger/v1/swagger.json`) и включает следующие основные группы маршрутов:
- `/health` — проверка доступности API и БД.
- `/api/auth/*` — регистрация, вход, профиль, смена имени/пароля, GitHub PAT.
- `/api/auth/me/bot/*` — управление привязкой и уведомлениями Telegram-бота (JWT).
- `/api/integrations/bot/*` — служебные маршруты привязки, операций и Outbox-уведомлений (`BotApiKey`).
- `/api/projects/*` — CRUD проектов (с пагинацией `PagedResultDto<ProjectDto>`), синхронизация с GitHub, проектные правила (`/api/projects/{projectSelector}/rules`).
- `/api/projects/{projectSelector}/commits/*` — список, получение и создание коммитов.
- `/api/projects/{projectSelector}/analyses/*` и `/api/analyses/*` — запуск анализа, история, получение по ID, фильтрация/сортировка результатов через `QUERY /api/analyses/{id}/results`.
- `/api/rules/{id}` — получение глобального правила по ID.
- `/api/admin/*` — управление пользователями, ролями и проектами владельцев (требует роль `Admin`).

Ошибки возвращаются в формате `ProblemDetails` (RFC 7807) с машинно-читаемым `errorCode` (`ApiErrorCodes`).

---

## 8. Архитектура CLI

CLI-клиент (`clients/Cli/NetScope.Cli.csproj`) построен на .NET 10 и `Spectre.Console.Cli`:
- **Точка входа:** [`clients/Cli/Program.cs`](clients/Cli/Program.cs) регистрирует 9 групп команд: `system`, `auth`, `github`, `bot`, `projects`, `commits`, `analyses`, `admin`, `rules`.
- **HTTP-клиент:** `ApiClient` и `CliApiClientFactory` (`clients/Cli/Api/Http/`) инкапсулируют `HttpClient`, подстановку `Authorization: Bearer <token>` и маппинг `ProblemDetails` через `ApiErrorMapper`.
- **DTO:** генерируемые и контрактные модели в `clients/Cli/Api/Contracts/Generated/NetScopeApiModels.g.cs`.
- **Хранение токена:** `CredentialCacheTokenStore` (`clients/Cli/Security/CredentialCacheTokenStore.cs`) на базе `ktsu.CredentialCache`.
- **Конфигурация:** `CliConfigService` (`clients/Cli/Configuration/`) управляет единым файлом конфигурации (`Api.BaseUrl`, `Output.Format`).
- **Коды завершения:** `ExitCodes` (`clients/Cli/Common/ExitCodes.cs`) обеспечивает предсказуемые коды возврата для скриптов и CI/CD.

---

## 8.1. Архитектура Telegram-бота (`clients/Bot`)

Клиент `clients/Bot/NetScope.Bot.csproj` (`.NET 10` / `Telegram.Bot`, Generic Host) работает как самостоятельный REST-клиент без прямого доступа к PostgreSQL:
- **Получение обновлений:** `TelegramPollingService` (long polling Telegram Bot API с `TELEGRAM_BOT_TOKEN`).
- **Обработка команд:** `ParsedBotCommand` (поддержка аргументов в двойных кавычках) и `BotCommandHandler` (`/start`, `/help`, `/projects`, `/project`, `/analyses`, `/analysis`, `/latest`, `/analyze`, `/status`, `/unlink`).
- **HTTP-клиент Backend:** `NetScopeBackendClient` с `SocketsHttpHandler`, сгенерированными через NSwag DTO (`NetScopeApiModels.g.cs`), заголовками `X-NetScope-Bot-Key` / `X-NetScope-Bot-User-Id` и каноническим кодированием селекторов `SelectorPath.Encode` (`sel_<base64url>`).
- **Доставка уведомлений Outbox:** `BotOutboxWorker` периодически вызывает `POST /api/integrations/bot/notifications/claim`, разбирает версионированный JSON Payload (`schemaVersion = 1`), отправляет сообщения через `TelegramMessageSender` (с разбиением > 4096 символов) и вызывает `/ack` либо `/retry`.

---

## 9. Взаимодействие CLI и Backend

Ниже разобраны 8 ключевых сценариев взаимодействия с указанием полной цепочки вызовов.

### Сценарий 1. Авторизация пользователя (`netscope auth login`)
- **Цепочка:** `netscope auth login "Admin"` → `LoginCommand` → `ApiClient.PostAsync` → `POST /api/auth/login` → `AuthController.Login` → `AuthService.LoginAsync` → `IUserRepository` (`AppDbContext` / `Users`) → `JwtTokenService` → `200 OK (AuthResponseDto)` → `CredentialCacheTokenStore.SaveAsync` → вывод статуса.
- В случае неверных учётных данных Backend возвращает `401 Unauthorized` (`ProblemDetails`), а CLI завершается с кодом `ExitCodes.AuthenticationFailed`.

### Сценарий 2. Получение списка проектов с пагинацией (`netscope projects list`)
- **Цепочка:** `netscope projects list --page 1 --page-size 20` → `ProjectsListCommand` → `ApiClient.GetAsync` → `GET /api/projects?page=1&pageSize=20` → `ProjectsController.GetAll` → `ProjectService.GetProjectsAsync` → `IProjectRepository` (`AppDbContext` / `Projects`) → `200 OK (PagedResultDto<ProjectDto>)` → табличный или JSON-вывод.

### Сценарий 3. Разрешение строкового селектора проекта (`netscope projects get`)
- **Цепочка:** `netscope projects get "MyProject"` → `ProjectsGetCommand` → `SelectorPath.Encode("MyProject")` (`sel_TXlQcm9qZWN0`) → `ApiClient.GetAsync` → `GET /api/projects/sel_TXlQcm9qZWN0` → `ProjectsController.GetById` → `ProjectService.ResolveProjectAsync` → `IProjectRepository` → `200 OK (ProjectDto)` (или `409 Conflict` при неоднозначности) → текстовая карточка / JSON.

Для передачи имени проекта или URL в одном сегменте URL CLI использует `SelectorPath.Encode` (`clients/Cli/Api/Http/SelectorPath.cs`, строки 39–58):

```csharp
public static string Encode(string selector)
{
    ArgumentException.ThrowIfNullOrWhiteSpace(selector);
    var value = selector.Trim();

    if (IsNumericId(value))
        return value;

    var bytes = Encoding.UTF8.GetBytes(value);
    var base64Url = Convert.ToBase64String(bytes)
        .TrimEnd('=')
        .Replace('+', '-')
        .Replace('/', '_');

    return SelPrefix + base64Url;
}
```

```mermaid
sequenceDiagram
    participant U as Пользователь
    participant CLI as NetScope CLI
    participant API as Backend API
    participant DB as PostgreSQL

    U->>CLI: netscope projects get "MyProject"
    CLI->>CLI: SelectorPath.Encode("MyProject") -> "sel_TXlQcm9qZWN0"
    CLI->>API: GET /api/projects/sel_TXlQcm9qZWN0
    API->>DB: Поиск проекта с учётом OwnerId / Admin
    DB-->>API: Найденный проект (или несколько -> 409)
    API-->>CLI: 200 OK (ProjectDto)
    CLI-->>U: Вывод карточки проекта / JSON
```

### Сценарий 4. Получение списка коммитов (`netscope commits list`)
- **Цепочка:** `netscope commits list <projectSelector>` → `CommitsListCommand` → `SelectorPath.Encode` → `ApiClient.GetAsync` → `GET /api/projects/{projectSelector}/commits` → `CommitsController.GetByProject` → `ProjectService.ResolveProjectAsync` + `CommitService.GetByProjectIdAsync` → `ICommitRepository` (`Commits`) → `200 OK (PagedResultDto<CommitDto>)` → таблица / JSON.

### Сценарий 5. Запуск анализа (`netscope analyses run`)
- **Цепочка:** `netscope analyses run <projectSelector>` → `AnalysesRunCommand` → `ApiClient.PostAsync` → `POST /api/projects/{projectSelector}/analyses` → `ProjectAnalysesController.Create` → `ProjectService.ResolveProjectAsync` + `AnalysisService.QueueAnalysisAsync` (выбор последнего коммита на сервере, если коммит не указан) → `IAnalysisRepository` (`Analyses`) → `202 Accepted (AnalysisDto, Status = Pending)` → вывод ID и статуса.

### Сценарий 6. Ожидание завершения анализа (`netscope analyses run --wait`)
- **Цепочка:** после `202 Accepted` `AnalysesRunCommand` в цикле каждые 10 секунд вызывает `GET /api/analyses/{analysisId}` → `GlobalAnalysesController.GetById` → `AnalysisService.GetByIdAsync` → `IAnalysisRepository` → `200 OK (AnalysisDto)`. Параллельно на сервере `AnalysisBackgroundService` захватывает задачу (Advisory Lock + Lease), запускает `CSharpAnalyzer`, `SqlAnalyzer`, `SecurityAnalyzer`, `DatabaseAnalyzer` (+ Docker `Database.Runner`) и сохраняет `AnalysisResults`. Опрос завершается при `Status == Completed` или `Failed`.

```mermaid
sequenceDiagram
    participant CLI as AnalysesRunCommand
    participant Ctrl as ProjectAnalysesController
    participant Svc as AnalysisService
    participant Worker as AnalysisBackgroundService

    CLI->>Ctrl: POST /api/projects/{sel}/analyses
    Ctrl->>Svc: Поставить анализ в очередь
    Svc-->>Ctrl: AnalysisDto (Status = Pending)
    Ctrl-->>CLI: 202 Accepted
    Worker->>Svc: Захват задачи (Advisory Lock + Lease)
    Svc->>Svc: Выполнение CSharp, Sql, Security, Database
    loop Опрос при --wait
        CLI->>Ctrl: GET /api/analyses/{id}
        Ctrl-->>CLI: Status = Running / Completed
    end
```

### Сценарий 7. Получение результатов анализа (`netscope analyses results query`)
- **Цепочка:** `netscope analyses results query <analysisId> --severity Warning --page 1` → `AnalysesResultsQueryCommand` → `ApiClient.SendAsync(QUERY)` → `QUERY /api/analyses/{analysisId}/results` (`AnalysisResultsQueryDto`) → `GlobalAnalysesController.QueryResults` → `AnalysisService.QueryResultsAsync` → `IAnalysisRepository` (`AnalysisResults`) → `200 OK (PagedResultDto<AnalysisResultDto>)` → общая таблица нарушений / JSON.

```mermaid
sequenceDiagram
    participant CLI as AnalysesResultsQueryCommand
    participant Ctrl as GlobalAnalysesController
    participant Svc as AnalysisService
    participant DB as PostgreSQL

    CLI->>Ctrl: QUERY /api/analyses/{id}/results (AnalysisResultsQueryDto)
    Ctrl->>Svc: QueryResultsAsync(analysisId, query, userId, isAdmin)
    Svc->>DB: Фильтрация, сортировка и пагинация AnalysisResults
    DB-->>Svc: Страница результатов + TotalCount
    Svc-->>Ctrl: PagedResultDto<AnalysisResultDto>
    Ctrl-->>CLI: 200 OK (JSON)
    CLI-->>U: Таблица нарушений / JSON
```

### Сценарий 8. Получение и изменение настроек правил проекта (`netscope projects rules`)
- **Цепочка (список/переключение):** `netscope projects rules enable <projectSelector> <ruleId>` → `ProjectRuleToggleCommand` → `ApiClient.PutAsync` → `PUT /api/projects/{projectSelector}/rules/{ruleId}` (`UpdateProjectRuleDto { IsEnabled = true }`) → `ProjectRulesController.UpdateProjectRule` → `ProjectService.ResolveProjectAsync` + `ProjectRuleService.UpdateRuleAsync` → `IProjectRuleRepository` (`ProjectRuleSettings`) → `200 OK (ProjectRuleDto)`.
- **Глобальное правило по ID:** `netscope rules get <ruleId>` обращается к `GET /api/rules/{ruleId}` (`ProjectRulesController`). Глобального списка правил (`GET /api/rules` / `rules list`) в системе нет.

---

## 10. Безопасность

- **JWT Bearer:** подпись HMAC-SHA256, проверка `Issuer`, `Audience` и срока действия.
- **Авторизация и защита от IDOR:** все проектные операции проверяют `OwnerId == userId` или наличие роли `Admin`.
- **Хранение паролей:** BCrypt (`PasswordHasher`).
- **Хранение GitHub PAT:** шифрование AES-256-GCM (`AesGcmTokenEncryptionService`) с ключом `Security:TokenEncryptionKey` из `.env`.
- **Безопасная обработка архивов:** защита от Zip Slip и лимиты размера архива (`ArchiveLimitExceededException`).
- **Изоляция анализатора БД:** выполнение `DatabaseAnalyzer.Runner` в контейнере без сети, без root и с read-only корневой ФС.
- **Сервисная аутентификация Telegram-бота (`BotApiKey`):** заголовок `X-NetScope-Bot-Key` проверяется `BotApiKeyAuthenticationHandler` (политика `BotPolicy`, лимит `BotIntegrationPolicy`), ключ изолирован от JWT и GitHub PAT; контекст пользователя передаётся через `X-NetScope-Bot-User-Id` и проверяется на каждом запросе в `BotAccessService`.
- **Санитизация ошибок Outbox:** `BotErrorSanitizer` очищает диагностические описания ошибок перед сохранением в `BotNotificationOutbox` и отправкой пользователю.

---

## 11. Тестирование

Решение содержит 8 тестовых проектов xUnit в каталоге `tests/`:
- `Backend.Tests` — модульные тесты сервисов/репозиториев и сквозные интеграционные тесты API (`WebApplicationFactory`, включая Bot API, Outbox и OpenAPI-контракт из 52 операций).
- `CSharpAnalyzer.Tests`, `SqlAnalyzer.Tests`, `SecurityAnalyzer.Tests` — модульные тесты правил Roslyn-анализаторов.
- `DatabaseAnalyzer.Tests` — тесты `RoslynMetadataExtractor`, `FluentApiParser`, `DataAnnotationParser`, маппинга ключей и правил `DB01`–`DB05`.
- `DatabaseAnalyzer.Runner.Tests` — тесты контрактов JSON, сборки аргументов Docker CLI и интеграционные тесты реального контейнера (`[DockerFact]`).
- `NetScope.Bot.Tests` — тесты команд, HTTP-клиента, `SelectorPath`, разбиения сообщений и конфигурации Telegram-бота.
- `NetScope.Cli.Tests` — тесты команд CLI (включая `netscope bot`, `projects`, `admin`, `github`).

### Команды запуска
```powershell
# Сборка решения
dotnet build CourseProject.slnx

# Запуск всех тестов решения (Backend и анализаторы)
dotnet test CourseProject.slnx --no-restore

# Запуск тестов клиентов
dotnet test tests/NetScope.Bot.Tests/NetScope.Bot.Tests.csproj
dotnet test tests/NetScope.Cli.Tests/NetScope.Cli.Tests.csproj
```

В текущем состоянии репозитория команда `dotnet test CourseProject.slnx --no-restore` завершается с кодом возврата `0`. Интеграционные тесты `[DockerFact]` требуют запущенного Docker Engine и собранного образа `netscope-database-analyzer:latest`.

---

## 12. Сборка и запуск

1. Скопируйте `.env.example` в `.env` и заполните обязательные секреты (`POSTGRES_PASSWORD`, `Jwt:Key`, `Security:TokenEncryptionKey`).
2. Запустите инфраструктуру и Backend:
   ```bash
   # Базовый стек:
   docker compose up -d --build

   # Вместе с Telegram-ботом (требуются TELEGRAM_BOT_TOKEN и BOT_API_KEY в .env):
   docker compose --profile bot up -d --build
   ```
3. Проверьте доступность API: `GET http://localhost:5000/health` и Swagger UI `http://localhost:5000/swagger`.
4. Установите или запустите CLI:
   - Из исходников: `dotnet run --project clients/Cli/NetScope.Cli.csproj -- system health`
   - Через установщик: `./installers/cli_installer.ps1` (Windows) или `./installers/cli_installer.sh` (Linux/macOS).

---

## 13. Итоговая схема архитектуры

```mermaid
flowchart TD
    User["Пользователь"] --> CLI["NetScope CLI (clients/Cli)"]
    User --> TG["Telegram"]
    TG <-->|"Long Polling / Bot API"| Bot["NetScope Bot (clients/Bot)"]
    CLI -->|"REST API (HTTP + JWT)"| Controllers["Controllers (src/Backend/Api)"]
    Bot -->|"REST API (X-NetScope-Bot-Key + BotUserId)"| Controllers
    Controllers --> Services["Services (src/Backend/Application)"]
    Services --> Repos["Repositories (src/Backend/Infrastructure)"]
    Repos --> EF["EF Core (AppDbContext)"]
    EF --> PG[("PostgreSQL 17")]
    Services -->|"GitHub REST API"| GitHub["GitHub"]
    Services -->|"IAnalyzer"| Roslyn["CSharp / Sql / Security / EF Extractor"]
    Roslyn -->|"JSON v1 + Docker CLI"| Runner["DatabaseAnalyzer.Runner (Docker)"]
```
