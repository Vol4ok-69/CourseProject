# План финальной стабилизации, рефакторинга и релиза NetScope

**Статус:** Утвержден
**Дата подготовки:** 15 декабря 2026 года  
**Базовая ветка:** `main` (после коммита `2ca0835`)  
**Назначение документа:** Единый пошаговый план доведения кодовой базы, клиентов, инфраструктуры, тестов и документации NetScope до релизного состояния и завершения этапа разработки курсового проекта.

---

## Глобальные инварианты и правила для агента

Эти правила обязательны на **каждом** этапе плана:

1. **Принцип Backend-first:** клиенты (`Desktop`, `Cli`, `Bot`) не дублируют серверную бизнес-логику и работают строго через документированный REST API.
2. **Изоляция анализатора БД (ADR-001):** `Database.Runner` сохраняет Zero Shared Code, запускается в изолированном контейнере (`--network none`), без `dotnet build` и `Assembly.LoadFrom` в процессе Backend.
3. **Запрет редактирования старых миграций EF Core:** существующие файлы в `src/Backend/Infrastructure/Data/Migrations/` не переписываются (за исключением технической проверки консистентности `ModelSnapshot` при смене namespace в Этапе 3 — без изменения DDL).
4. **Синхронизация OpenAPI:** при любом изменении контроллеров/DTO обязательно обновляется корневой `swagger.json` и перегенерируются модели CLI, Bot и Desktop (`Generate-ApiModels.ps1 -Check` и `npm run api:check`).
5. **Безопасность и секреты:** JWT, пароли, GitHub PAT, `BOT_API_KEY`, `TELEGRAM_BOT_TOKEN` и строки подключения никогда не попадают в логи, URL, код или `.env.example`.
6. **Запрет на `.docx` до Этапа 11:** никакие `.docx` файлы в `docs/` не затрагиваются на этапах 1–10.
7. **Границы коммитов:** агент не выполняет `git commit` и `git push` самостоятельно без явной команды пользователя; каждый этап завершается полным прогоном профильных тестов и отчётом по `git status --short`.

---

## Сводная таблица этапов

| Этап | Название | Статус | Основной результат |
| :--- | :--- | :--- | :--- |
| **1** | Уязвимости NuGet, предупреждения сборки и XML-документация | Выполнен | 0 уязвимостей `NU1903`, чистые XML-комментарии, исправленные `CA*` дефекты и единый `.editorconfig` |
| **2** | Ревизия БД: N+1, запросы и справочники | Выполнен | Оптимизированные репозитории без N+1 и зафиксированная роль FK-справочников |
| **3** | Структура решения, нейминг, `NetScope.*` и унификация правил | Выполнен | Единые namespace `NetScope.*`, чистая структура, единая конфигурация правил, фиксы `SQL005`/`SQL002`/`SEC007` |
| **4** | Конфигурация, `.env` и Docker-контейнеризация | Выполнен | Все магические числа в `Options` + `.env`, оптимизированные Dockerfile и Compose |
| **5** | Синхронизация Desktop ↔ CLI | Выполнен | Функциональный паритет клиентов + обновлённый `tests/test_cli.ps1` |
| **6** | Переработка Telegram-бота (интерактивный UX) | Выполнен | Навигация inline-кнопками, `CallbackQuery`, `setMyCommands`, дружелюбный `/start` |
| **7** | Аудит всех тестов + новый `tests/test_all.ps1` | Выполнен | Чистый набор реальных тестов и единый раннер всех проверок (`Passed: 8 | Failed: 0 | Skipped: 0`) |
| **8** | Ревизия `docs/` (без `.docx`) | Выполнен | Удаление мусора/устаревших файлов, актуализация техдокументации |
| **9** | Релиз CLI и Desktop (с установщиком) | Выполнен | Self-contained релиз CLI `2.0.0` (`win-x64`, `linux-x64`, `osx-arm64`), сборка Desktop `2.0.0` (`win-x64`), установщики и `SHA256SUMS.txt` |
| **10** | Финальная сквозная верификация (Code Freeze) | В плане | Полный прогон `test_all.ps1` на живом Docker-стенде, релизный тег |
| **11** | Диаграммы, пояснительная записка и `README.md` | В плане | Обновлённые `.drawio`, `ERD.png`, `Пояснительная записка.docx` и новый `README.md` |

---

## Этап 1. Уязвимости NuGet, предупреждения сборки и XML-документация

### Цель
Довести Release-сборку решения до **0 предупреждений безопасности (`NU1903`)**, **0 ошибок XML-документации (`CS1591`/`CS1571`/`CS1573`)** и исправить реальные замечания анализаторов .NET (`latest-recommended`), закрепив правила в корневом `.editorconfig`.

### Задачи
1. **Закрытие уязвимостей NuGet (`NU1903`):**
   - Устранить предупреждения `GHSA-jhxf-6qff-p2jg` и `GHSA-mr7c-36pq-2g89` в `Api.csproj`, `Infrastructure.csproj` и `Backend.Tests.csproj`:
     - обновить/закрепить `Microsoft.Bcl.Cryptography` до безопасной версии (`10.0.16+`);
     - обновить/закрепить `System.Text.Json` до безопасной версии (`11.0.1+`).
   - Проверить `dotnet list CourseProject.slnx package --vulnerable --include-transitive` — список уязвимостей должен быть пуст.
2. **XML-комментарии (`CS1591` — 46, `CS1573` — 4, `CS1571` — 4):**
   - Дописать отсутствующие XML-комментарии `<summary>` и `<param>` для всех публичных типов и членов в проектах с `<GenerateDocumentationFile>true</GenerateDocumentationFile>` (`Api`, `Application`).
   - Устранить несоответствия и дубликаты тегов `<param>` (`CS1571`, `CS1573`).
3. **Исправление реальных предупреждений качества, ресурсов и производительности (`latest-recommended`):**
   - **Токены отмены:** `CA2016` (28 — проброс `CancellationToken`), `CA2250` (6 — `ThrowIfCancellationRequested`), `CA1068` (6 — `CancellationToken` последним параметром там, где это не ломает внешние контракты/интерфейсы).
   - **Ресурсы и кэширование:** `CA1869` (8 — вынести `JsonSerializerOptions` в `static readonly` поля), `CA1816` (2 — `GC.SuppressFinalize`), `CA2000` (обернуть `new StringContent(...)` в `using` в `ProjectRuleToggleCommand.cs` и `AnalysesResultsQueryCommand.cs`).
   - **Корректность кода:** `CA1310` (42) и `CA1862` (10) — явный `StringComparison.Ordinal` / `OrdinalIgnoreCase`, `CA1806` (2 — не игнорировать возвращаемый результат), `CA2201` (6 — использовать специализированные типы исключений вместо базового `Exception`), `CA1050` (2 — перенести типы в namespace).
   - **Мелкая чистка:** `CA1866` (28), `CA1865` (10), `CA2249` (4), `CA1868` (2), `CA1825` (2), `CA1826` (6), `CA1805` (4), `CA2263` (12), `CA1861` (22), `CA1835` (10), `CA1870` (2) — исправить там, где правка локальна и не усложняет код.
   - **Сборка:** проверить причину `MSB3061` (4) при параллельной сборке (блокировка/коллизия файлов).
4. **Настройка `.editorconfig` (отключение шума):**
   - Добавить/актуализировать корневой `.editorconfig` с явным обоснованием отключения неприменимых для прикладного решения правил:
     - `CA1707 = none` для `tests/**` (стандартный стиль именования xUnit-тестов с `_`);
     - `CA1848 = none`, `CA1873 = none` (source-generated `LoggerMessage` избыточен);
     - `CA1305 = none`, `CA1304 = none`, `CA1311 = none` (культура в локализованных сообщениях);
     - `CA1000 = none`, `CA1051 = none`, `CA1711 = none`, `CA1716 = none`, `CA1720 = none`, `CA1822 = none`, `CA1859 = none` (библиотечные/вкусовые правила, не ломающие контракты).

### Критерии приёмки
- `dotnet build CourseProject.slnx -c Release --no-incremental` завершается с **0 предупреждений**.
- `dotnet build CourseProject.slnx -c Release --no-incremental -p:AnalysisLevel=latest-recommended` завершается с **0 предупреждений** (с учётом `.editorconfig`).
- `dotnet list CourseProject.slnx package --vulnerable --include-transitive` не показывает уязвимостей.
- Все тесты (`CourseProject.slnx`, `NetScope.Cli.Tests`, `NetScope.Bot.Tests`) зелёные.

---

## Этап 2. Ревизия БД: N+1, запросы и таблицы-справочники

### Цель
Убедиться, что все запросы к PostgreSQL эффективны, не содержат N+1 и лишней загрузки данных, а роль таблиц-справочников чётко определена и подтверждена схемой.

### Задачи
1. **Аудит всех репозиториев (`src/Backend/Infrastructure/Repository/`):**
   - Проверить `AnalysisRepository`, `ProjectRepository`, `CommitRepository`, `ProjectRuleRepository`, `UserRepository`, `RoleRepository`, `DashboardReadRepository`, `BotAccountRepository`, `BotLinkTokenRepository`, `BotNotificationRepository`.
   - Выявить и устранить:
     - любые N+1 запросы (запросы к БД внутри циклов `foreach`/`for`);
     - избыточные `Include` / `ThenInclude`, которые не используются в вызывающем сервисе;
     - отсутствие `.AsNoTracking()` на read-only запросах;
     - потенциальный cartesian explosion при множественных `Include` коллекций (применить `.AsSplitQuery()` там, где загружаются `Results` вместе со связанными сущностями, например `GetLatestByProjectIdAsync`, `GetByIdForProjectAsync`).
2. **Ревизия таблиц-справочников (`AnalysisStatuses`, `AnalyzerTypes`, `Severities`):**
   - Проверить `AppDbContext.cs`, конфигурации в `src/Backend/Infrastructure/Data/Configurations/` и миграции.
   - Проверить, что внешние ключи (FK) от `Analyses.Status`, `AnalysisRules.AnalyzerType`, `AnalysisResults.Severity` (и `ProjectRuleSettings.SeverityOverride`) действительно ссылаются на таблицы-справочники в PostgreSQL и данные в них синхронизированы с enum'ами `Domain.Enums`.
   - Зафиксировать их роль в XML-комментариях сущностей/конфигураций как **FK-справочников целостности схемы БД** (без добавления бессмысленных `JOIN` в горячие запросы).

### Критерии приёмки
- Ни в одном репозитории нет N+1 запросов и read-запросов без `AsNoTracking()`.
- Все тесты `Backend.Tests` (включая интеграционные тесты на PostgreSQL) проходят без регрессий.

---

## Этап 3. Структура решения, нейминг, namespace `NetScope.*` и унификация правил

### Цель
Привести всё решение к единому стилю именования файлов, папок, классов, полей, переменных и пространств имён с префиксом `NetScope.`, убрать legacy-артефакты, унифицировать конфигурацию правил и закрыть подтверждённые дефекты точности анализаторов.

### 3.1. Единая схема пространств имён (`NetScope.*`)
Добавить префикс `NetScope.` во все проекты решения (и прописать `<RootNamespace>` в `.csproj`):

- **Клиенты:**
  - `clients/Cli` → `NetScope.Cli` (проверить единообразие всех подпапок)
  - `clients/Bot` → `NetScope.Bot` (проверить единообразие всех подпапок)
- **Backend:**
  - `src/Backend/Api` → `NetScope.Backend.Api`
  - `src/Backend/Application` → `NetScope.Backend.Application`
  - `src/Backend/Domain` → `NetScope.Backend.Domain`
  - `src/Backend/Infrastructure` → `NetScope.Backend.Infrastructure`
- **Анализаторы:**
  - `src/Analyzers/CSharp` → `NetScope.Analyzers.CSharpAnalyzer`
  - `src/Analyzers/Database` → `NetScope.Analyzers.DatabaseAnalyzer`
  - `src/Analyzers/Database.Runner` → `NetScope.Analyzers.DatabaseAnalyzer.Runner`
  - `src/Analyzers/Security` → `NetScope.Analyzers.SecurityAnalyzer`
  - `src/Analyzers/Sql` → `NetScope.Analyzers.SqlAnalyzer`
- **Тесты:**
  - `tests/Backend.Tests` → `NetScope.Backend.Tests`
  - `tests/CSharpAnalyzer.Tests` → `NetScope.Analyzers.CSharpAnalyzer.Tests`
  - `tests/DatabaseAnalyzer.Tests` → `NetScope.Analyzers.DatabaseAnalyzer.Tests`
  - `tests/DatabaseAnalyzer.Runner.Tests` → `NetScope.Analyzers.DatabaseAnalyzer.Runner.Tests`
  - `tests/SecurityAnalyzer.Tests` → `NetScope.Analyzers.SecurityAnalyzer.Tests`
  - `tests/SqlAnalyzer.Tests` → `NetScope.Analyzers.SqlAnalyzer.Tests`
  - `tests/NetScope.Cli.Tests` → `NetScope.Cli.Tests`
  - `tests/NetScope.Bot.Tests` → `NetScope.Bot.Tests`

> **Важные ограничения миграции namespace:**
> - Обновить категории логов в `src/Backend/Api/appsettings.json` и `appsettings.Development.json` под новые namespace (`NetScope.Backend.Application.Services.AnalysisService`, `NetScope.Backend.Api.BackgroundServices.AnalysisBackgroundService`, `NetScope.Backend.Infrastructure.GitHub.RepositorySourceService`, `NetScope.Analyzers.DatabaseAnalyzer`, `NetScope.Backend.Api.Common.ApiJwtEvents`).
> - Проверить `AppDbContextModelSnapshot.cs` и существующие миграции EF Core: после смены namespace `Domain.Entities.*` → `NetScope.Backend.Domain.Entities.*` не должно появляться ложных pending model changes, а чистая БД PostgreSQL должна мигрироваться без ошибок.
> - Сохранить `<AssemblyName>` (либо синхронно обновить `Dockerfile`, `Dockerfile.database-analyzer` и пути к XML-документации Swagger в `Program.cs`).
> - Сохранить Zero Shared Code между `DatabaseAnalyzer` и `Database.Runner`.

### 3.2. Единая структура и нейминг правил, чистка legacy
- Переименовать старые правила C# в единый формат:
  - `LargeClassRule.cs` (`LargeClassRule`) → `CSharp001LargeClassRule.cs` (`CSharp001LargeClassRule`)
  - `LongMethodRule.cs` (`LongMethodRule`) → `CSharp002LongMethodRule.cs` (`CSharp002LongMethodRule`)
- Исправить несоответствия расположения и namespace (включая `src/Analyzers/Database/Roslyn/SourceLocation.cs`, у которого был namespace `Metadata`).
- Проверить единый стиль именования приватных полей (`_camelCase`), констант (`PascalCase`), методов и локальных переменных во всех проектах `src/`.
- Провести ревизию неиспользуемых legacy-классов в `src/Analyzers/Database/` (например, старый `EfCoreMetadataMapper` / неиспользуемые провайдеры после ADR-001) — удалить мёртвый код, если на него не завязаны актуальные контракты.

### 3.3. Унификация конфигурации правил
- Обеспечить единый источник правды для дефолтных параметров правил (`RuleConfigurationCatalog`): исключить расхождения между захардкоженными константами внутри классов правил и каталогом конфигурации.
- Убедиться, что все 46 правил (включая `CSharp`, `Security`, `Sql`, `Database`) читают конфигурацию единообразно без костылей.

### 3.4. Точечные исправления точности анализаторов (по итогам аудита `#26`)
1. **`SQL005` (`Sql005SyncDbCallInAsyncRule`):** исключить вызовы на in-memory коллекциях EF Core (`*.Local.*`, `ChangeTracker.Entries*()`), устранив ложные срабатывания.
2. **`SQL002` (`Sql002SelectStarRule`):** не выдавать срабатывание на `SELECT *` внутри `FromSqlRaw` / `FromSqlInterpolated` (где EF Core требует все столбцы сущности).
3. **`SEC007` (`LocalProcessAdapter` и `EfCoreModelInspector`):** перевести передачу аргументов запуска `dotnet` с интерполированной строки `Arguments` на `ProcessStartInfo.ArgumentList.Add(...)`.

### Критерии приёмки
- `dotnet build CourseProject.slnx` и `dotnet test CourseProject.slnx` проходят без ошибок и предупреждений по namespace.
- `NetScope.Cli.Tests` и `NetScope.Bot.Tests` зелёные; `OpenApiContractIntegrationTests` зелёный; `docker compose build` собирает `backend` и `database-analyzer-build` без ошибок.
- Добавлены/обновлены негативные тесты для `SQL005` и `SQL002`.

---

## Этап 4. Конфигурация, `.env` и Docker-контейнеризация

### Цель
Убрать магические числа из сервисов и фоновых воркеров, вынеся всю настраиваемую конфигурацию в валидируемые `Options`-классы и `.env`, а также оптимизировать Docker-сборку.

### Задачи
1. **Инвентаризация и вынос магических чисел в `Options` + `.env`:**
   - **Очередь и воркеры (`AnalysisQueueOptions`):**
     - `AnalysisBackgroundService`: `DefaultLeaseDuration` (2 мин), `PollingDelay` (2 сек), `ErrorRetryDelay` (5 сек);
     - `AnalysisCleanupBackgroundService`: `Interval` (1 мин), `InitialDelay` (15 сек);
     - `AnalysisService`: `CriticalOperationTimeout` (30 сек), `MaxAttempts` по умолчанию (3), `RetryBaseDelay` / `RetryMaxDelay`.
   - **Лимиты архивов и хранилища (`RepositorySourceOptions`):**
     - `RepositorySourceService`: `MaxArchiveSizeBytes` (50 MiB), `MaxSingleFileSizeBytes` (50 MiB), `MaxTotalExtractedSizeBytes` (250 MiB), `MaxFileCount` (10 000), `Storage:AnalysisPath`.
   - **Изолированный контейнер анализатора БД (`DatabaseAnalyzerOptions`):**
     - `DatabaseContainerRunner`: `Image` (`netscope-database-analyzer:latest`), `ContainerTimeoutSeconds` (60 сек), `MaxOutputFileSizeBytes` (10 MiB), `MaxFindings` (1000).
   - **Rate Limiting (`RateLimitingOptions`):**
     - Параметры `AuthPolicy` и `BotIntegrationPolicy` в `Program.cs` (лимит токенов, период пополнения).
   - **Валидация на старте:** каждый `Options`-класс имеет разумные значения по умолчанию и строгую валидацию диапазонов (как `BotOptions` и `BotClientOptions`), чтобы некорректный `.env` падал сразу при запуске с понятным сообщением.
   - *(Примечание: параметры отдельных 46 правил анализа остаются в `RuleConfigurationCatalog` и PostgreSQL `ProjectRuleSettings.Configuration`, чтобы не раздувать `.env`.)*
2. **Синхронизация `.env.example`, `appsettings.json` и `docker-compose.yml`:**
   - Проверить каждую переменную в `.env.example` — ни одной «мёртвой» или неиспользуемой переменной, все новые параметры сгруппированы по блокам с комментариями и дефолтами.
   - Пробросить все новые настройки в `docker-compose.yml` через `${VAR:-default}`.
3. **Ревизия Docker-контейнеризации:**
   - Проверить `infrastructure/docker/Dockerfile`, `Dockerfile.bot`, `Dockerfile.database-analyzer` и `.dockerignore`.
   - Проверить кэширование слоёв `dotnet restore`, минимизацию контекста сборки (исключение `dumps/`, `logs/`, `docs/`, `clients/Desktop/node_modules/`, `TestResults/` в `.dockerignore`), права non-root пользователей, `healthcheck` и ротацию логов (`logging` драйвер Docker при необходимости).
   - Проверить воспроизводимость `docker compose up -d --build` (включая профиль `--profile bot`).

### Критерии приёмки
- Все выявленные магические числа заменены на `Options` с unit-тестами валидации.
- `docker compose config` валиден, все образы собираются и стартуют в `healthy` состоянии.
- `.env.example` полностью синхронизирован с `docker-compose.yml` и кодом.

---

## Этап 5. Синхронизация функционала Desktop ↔ CLI

### Цель
Достичь функционального паритета между NetScope Desktop и NetScope CLI.

### Задачи
1. **Доработка CLI (`clients/Cli`) до паритета с Desktop:**
   - `netscope dashboard` (`GET /api/dashboard/overview`) — табличная сводка и `--output json`.
   - Глобальный список анализов: `netscope analyses list --all [--project <ID>] [--status <STATUS>] [--page N] [--page-size N]` (или отдельная подкоманда `netscope analyses list-all`, обращающаяся к `GET /api/analyses`).
   - Глобальное удаление анализа по ID: `netscope analyses delete-by-id <ANALYSIS_ID> [-y|--yes]` (`DELETE /api/analyses/{id}`).
   - Экспорт замечаний анализа в JSON-файл с фильтрами: `netscope analyses export <ANALYSIS_ID> --out <FILE> [--severity ...] [--analyzer ...] [--rule ...] [--group flat|byFile|byRule]` (используя `GET /api/analyses/{id}`).
2. **Проверка обратного паритета (CLI → Desktop):**
   - Проверить все команды CLI (`auth`, `github`, `bot`, `projects`, `projects rules`, `commits`, `analyses`, `admin`, `rules`, `system`) на наличие соответствующих возможностей в Desktop; закрыть выявленные пробелы (если есть).
3. **Обновление `tests/test_cli.ps1` и `tests/NetScope.Cli.Tests/`:**
   - Покрыть новые команды unit-тестами в `NetScope.Cli.Tests` и проверками `--help`/валидации/интеграции в `tests/test_cli.ps1`.

### Критерии приёмки
- Все новые команды CLI работают в `table` и `json` режимах и задокументированы в `--help`.
- `NetScope.Cli.Tests` и `tests/test_cli.ps1` полностью зелёные.

---

## Этап 6. Переработка Telegram-бота (интерактивный UX)

### Цель
Сделать Telegram-бота удобным для повседневного использования без ручного набора сложных команд и ID: управление через inline-кнопки, понятное меню и дружелюбные тексты.

### Задачи
1. **Инфраструктура Telegram (`clients/Bot/Telegram/`):**
   - В `TelegramPollingService`: расширить `AllowedUpdates` до `[UpdateType.Message, UpdateType.CallbackQuery]`.
   - При старте бота вызывать `SetMyCommands` (регистрация выпадающего меню команд Telegram: `/start`, `/menu`, `/projects`, `/status`, `/help`, `/unlink`) и при возможности `SetMyDescription` / `SetMyShortDescription`.
   - Расширить `ITelegramMessageSender` и `TelegramMessageSender`: поддержка отправки сообщений с `InlineKeyboardMarkup`, редактирования существующего сообщения (`EditMessageText` для плавной навигации без спама новыми сообщениями) и обязательного `AnswerCallbackQuery`.
2. **Дружелюбное приветствие и онбординг (`/start`, `/help`):**
   - Убрать технические сырые REST-пути (`POST /api/auth/me/bot/link-token`) из текстов для пользователя; заменить на понятную инструкцию («Откройте NetScope Desktop → Аккаунт → Telegram-бот или выполните `netscope bot link`»).
   - После успешной привязки сразу показывать **Главное меню** с inline-кнопками.
3. **Кнопочная навигация (callback-роутер):**
   - **Главное меню:** «Мои проекты», «Последние анализы», «Статус привязки», «Помощь».
   - **Проекты (с пагинацией):** список проектов кнопками → карточка проекта с кнопками «Запустить анализ», «Анализы проекта», «Последний анализ», «← К проектам».
   - **Анализы проекта (с пагинацией):** список анализов кнопками → карточка анализа (статус, счётчики по критичности, кнопка «Показать замечания», «← К проекту»).
   - **Подтверждение опасных действий:** отвязка (`/unlink`) через кнопки «Да, отвязать» / «Отмена».
   - **Outbox-уведомления (`BotOutboxWorker`):** прикреплять к уведомлению о завершении/ошибке анализа inline-кнопки «Подробнее об анализе» и «Повторить анализ» (при сбое).
   - **Обратная совместимость:** все прежние текстовые команды (`/projects`, `/project`, `/analyses`, `/analysis`, `/latest`, `/analyze`, `/status`, `/unlink`) продолжают работать.

### Критерии приёмки
- Весь основной сценарий в боте проходится исключительно нажатиями кнопок без ручного ввода ID.
- Callback-данные укладываются в лимит Telegram (64 байта) и безопасно валидируются.
- `NetScope.Bot.Tests` дополнен тестами на callback-навигацию, пагинацию, отвязку и кнопки в Outbox-уведомлениях.

---

## Этап 7. Аудит всех тестов и новый `tests/test_all.ps1`

### Цель
Проверить качество и достоверность всей тестовой базы (убрать «липовые» проверки, закрыть пробелы) и создать единый скрипт полного прогона всех проверок проекта.

### Задачи
1. **Поочерёдная ревизия всех тестовых проектов:**
   - `NetScope.Backend.Tests` (Unit + Integration)
   - `NetScope.Analyzers.CSharpAnalyzer.Tests`
   - `NetScope.Analyzers.DatabaseAnalyzer.Tests`
   - `NetScope.Analyzers.DatabaseAnalyzer.Runner.Tests`
   - `NetScope.Analyzers.SecurityAnalyzer.Tests`
   - `NetScope.Analyzers.SqlAnalyzer.Tests`
   - `NetScope.Cli.Tests`
   - `NetScope.Bot.Tests`
   - `clients/Desktop` (Vitest)
   - Для каждого проекта проверить:
     - тестируется ли реальная логика, а не мок самого себя / тривиальные геттеры;
     - нет ли пропущенных (`[Skip]`) тестов без веской причины;
     - покрыты ли все критические ветки, новые `Options`, команды CLI, callback'и бота, удаление/экспорт/PromptBuilder в Desktop.
   - Слабые или дублирующие тесты переписать на содержательные проверки или удалить; недостающие сценарии дописать.
2. **Переработка `tests/test_all.ps1`:**
   - Перенести текущий HTTP smoke-скрипт из `tests/test_all.ps1` в `tests/test_api_smoke.ps1` (актуализировав его под текущие эндпоинты).
   - Сделать `tests/test_all.ps1` единым оркестратором проверок с чёткой сводкой (Pass / Fail / Skip, время выполнения, ненулевой exit code при любой ошибке):
     1. `dotnet test CourseProject.slnx`
     2. `dotnet test tests/NetScope.Cli.Tests/NetScope.Cli.Tests.csproj`
     3. `dotnet test tests/NetScope.Bot.Tests/NetScope.Bot.Tests.csproj`
     4. `clients/Desktop`: `npm test` и `npm run build` (`api:check` + `tsc -b` + `vite build`)
     5. Проверка отсутствия OpenAPI contract drift (`Generate-ApiModels.ps1 -Check` для CLI и Bot)
     6. Запуск `tests/test_cli.ps1` (с параметром `-SkipLive` для офлайн-режима и полным прогоном при запущенном Backend)
     7. Опциональный флаг `-IncludeApiSmoke` для запуска `tests/test_api_smoke.ps1` против живого стенда.

### Критерии приёмки
- Полный прогон `.\tests\test_all.ps1` проходит с `exit code 0`.
- По результатам аудита тестов составлена краткая ведомость (что удалено, что переписано, что добавлено).

---

## Этап 8. Ревизия `docs/` (без `.docx`)

### Цель
Навести порядок в папке `docs/`, убрать устаревшие и мусорные файлы, синхронизировать оставшуюся техническую документацию с реальным состоянием кода.

### Задачи
1. **Инвентаризация `docs/` (строго НЕ трогая `*.docx` и `*.pdf`):**
   - Проверить все `.md`, `.json`, `.txt`, `.ini` файлы в корне `docs/`, `docs/audits/`, `docs/plans/`, `docs/architecture/`.
   - Удалить мусор и потерявшие актуальность артефакты (например, `docs/desktop.ini`, `docs/Дампы (1).md`, `docs/Правила-базы-данных.txt`, устаревшие/завершённые промежуточные аудиты и отчёты, если они больше не нужны — с предварительным списком на согласование перед удалением).
   - Сохранить актуальные архитектурные спецификации (`docs/architecture/database-analyzer-isolation.md`, JSON-схемы `schemas/*.json`) и итоговые планы.
2. **Актуализация ключевой техдокументации:**
   - `docs/Технический регламент.md` (новые namespace `NetScope.*`, 46 правил, Serilog с ротацией, `Options`/`.env`, удаление анализов, Desktop Export/PromptBuilder, интерактивный Bot).
   - `docs/Исполнительное резюме.md` (актуальные метрики, состав модулей, тестовое покрытие).
   - `docs/CLI-Technical-Standard.md` (новые команды CLI из Этапа 5 и удаления анализов).
   - *(Корневой `README.md` переписывается полностью в Этапе 11.)*

### Критерии приёмки
- В `docs/` нет мусора, битых ссылок и противоречий с кодом.
- Ни один `.docx` файл не изменён.

---

## Этап 9. Релиз CLI и Desktop (с установщиком)

### Цель
Собрать релизные артефакты CLI и Desktop, проверить установщики на чистом сценарии.

### Задачи
1. **Релиз CLI (`clients/Cli`):**
   - Обновить версию в `NetScope.Cli.csproj` (например, `1.0.0`).
   - Проверить self-contained публикацию (`dotnet publish -c Release -r win-x64 --self-contained true` / `linux-x64`).
   - Проверить и при необходимости обновить скрипты `installers/cli_installer.ps1`, `cli_installer.sh`, `cli_uninstaller.ps1`, `cli_uninstaller.sh` и их тесты в `installers/tests/`.
2. **Релиз Desktop (`clients/Desktop`):**
   - Обновить версию в `package.json`, `src-tauri/tauri.conf.json` и `src-tauri/Cargo.toml` (например, `1.0.0`).
   - Проверить настройки бандла в `src-tauri/tauri.conf.json` (название, иконки, идентификатор, target `nsis` / `msi` для Windows).
   - Выполнить релизную сборку `npm run tauri:build`, получить готовый установщик `.exe` (NSIS) / `.msi`.
   - Проверить установку, запуск установленного приложения, подключение к Docker Backend и удаление.

### Критерии приёмки
- Установщик Desktop (`.exe`/`.msi`) собран и проверен вживую.
- Установленный CLI (`netscope --version`) работает из `PATH` со всеми новыми командами.

---

## Этап 10. Финальная сквозная верификация (Code Freeze)

### Цель
Провести итоговую приёмку всей системы целиком перед переходом к оформлению курсовой работы.

### Задачи
1. Полная чистая пересборка стенда: `docker compose down && docker compose --profile bot up -d --build`.
2. Полный прогон `.\tests\test_all.ps1 -IncludeApiSmoke` против живого стенда.
3. Ручной e2e-чек-лист на установленных релизах:
   - Desktop: вход, синхронизация GitHub, настройка правила, запуск анализа, просмотр результатов, экспорт JSON, сборка промпта с деревом файлов, удаление ошибочного анализа.
   - CLI: `health`, `dashboard`, `projects`, `analyses run --wait`, `analyses export`, `analyses delete`, `bot link`.
   - Telegram Bot: привязка, навигация кнопками по проектам/анализам, получение уведомления с кнопками.
   - Логи: проверка чистых файлов в `logs/netscope-*.log` без ошибок и утечек секретов.
4. Фиксация релизного тега (`git tag v1.0.0`) — **разработка кода завершена**.

---

## Этап 11. Диаграммы, пояснительная записка и `README.md`

### Цель
Финализировать графические материалы, документацию репозитория и пояснительную записку к курсовому проекту.

### Задачи
1. **Диаграммы:**
   - Актуализировать `docs/Архитектура проекта.drawio`, `docs/diagrams.drawio` (с учётом Desktop, Telegram Bot, Serilog, обновлённого конвейера анализа и 46 правил).
   - Обновить `docs/ERD.png` под финальную схему PostgreSQL.
2. **Пояснительная записка (`docs/Пояснительная записка.docx`):**
   - Обновить готовые разделы с учётом финальной архитектуры, актуальных метрик, скриншотов Desktop/CLI/Bot и результатов тестирования.
   - Дописать оставшиеся разделы.
3. **Корневой `README.md`:**
   - Написать с нуля чистый, структурированный и презентабельный `README.md` (обзор NetScope, архитектура, быстрый старт через Docker Compose, настройка `.env`, установка CLI и Desktop, запуск Telegram-бота, команды тестирования).