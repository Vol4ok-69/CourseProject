# NetScope CLI – технический стандарт

**Статус:** действующий технический стандарт реализованного CLI
**Компонент:** `clients/Cli`  
**Платформа:** .NET 10  
**Интерфейс:** Spectre.Console  
**Назначение документа:** зафиксировать назначение, пользовательский интерфейс, архитектурные ограничения, правила взаимодействия с REST API, безопасность, конфигурацию, вывод и распространение NetScope CLI.

> CLI реализован как отдельный проект в `clients/Cli` (`NetScope.Cli`) на .NET 10 и Spectre.Console. Поддерживает команду `dashboard` и все 9 групп команд (`system`, `auth`, `github`, `bot`, `projects`, `commits`, `analyses`, `admin`, `rules`), покрывая все 46 пользовательских и административных операций JWT REST API Backend (+ `GET /health`).

------------------------------------------------------------------------

## 1. Назначение и границы ответственности

NetScope CLI – полноценный кроссплатформенный клиент системы NetScope, предоставляющий пользователю доступ ко всем пользовательским и административным операциям, которые доступны через публичный REST API.

Основные сценарии:

- регистрация, вход, выход и управление текущим профилем;
- просмотр и изменение пользовательских данных, включая имя пользователя и пароль;
- подключение, проверка состояния и отключение GitHub-интеграции;
- полный цикл управления проектами: просмотр, создание, получение, изменение и удаление;
- просмотр проектов текущего пользователя, всех проектов администратора и проектов выбранного владельца;
- просмотр, регистрация и получение коммитов проекта;
- синхронизация истории коммитов проекта с GitHub;
- запуск анализа проекта или конкретного коммита, просмотр истории и подробных результатов;
- административное управление пользователями: просмотр, получение, изменение имени, изменение роли и удаление;
- проверка состояния API;
- использование команд в интерактивной консоли, скриптах и CI/CD.

CLI является тонким клиентом backend и не реализует предметную логику системы. Он отвечает за разбор команд, проверку пользовательского ввода на уровне CLI, взаимодействие с REST API, управление локальной сессией, представление данных и передачу результата вызывающей среде.

### 1.1. Запрещённые обязанности

CLI не должен:

- подключаться непосредственно к PostgreSQL или другой внутренней базе данных;
- использовать EF Core, репозитории backend или внутренние серверные сервисы;
- запускать анализаторы локально;
- самостоятельно определять правила анализа и формировать результаты анализа;
- повторять бизнес-логику выбора коммита, постановки задачи в очередь, дедупликации и контроля доступа, если соответствующее поведение уже реализовано API;
- обращаться к внутренним классам backend через ссылки на проекты решения вместо REST API;
- обходить авторизацию и серверную проверку владельца проекта.

Все операции с данными и бизнес-состоянием выполняются backend через публичный REST API.

## 2. Технологическая основа и размещение

| Параметр                | Решение               |
|-------------------------|-----------------------|
| Имя приложения          | `NetScope CLI`        |
| Имя исполняемой команды | `netscope`            |
| Исходный каталог        | `clients/Cli`         |
| Платформа               | .NET 10               |
| Консольный интерфейс    | Spectre.Console       |
| Транспорт               | HTTP(S), REST API     |
| Формат обмена           | JSON                  |
| Аутентификация          | JWT Bearer            |
| Целевые ОС              | Windows, Linux, macOS |

CLI должен собираться и публиковаться независимо от backend. Появление CLI не должно создавать обязательную зависимость серверных проектов от клиентского проекта.

## 3. Архитектурные принципы

### 3.1. API-first и контрактная интеграция

REST API является единственным источником данных и бизнес-операций для CLI. Клиентские DTO должны соответствовать внешнему контракту API, а не внутренним доменным сущностям backend.

При разработке необходимо использовать актуальную OpenAPI-спецификацию, генерируемую работающим приложением по адресу `/swagger/v1/swagger.json` (если Swagger включён в конфигурации среды). Корневой `swagger.json` в репозитории может быть статическим снимком и не должен автоматически считаться актуальным без проверки.

### 3.2. Тонкий клиент

CLI не принимает решений, принадлежащих backend. Например, если при запуске анализа не указан коммит, CLI не загружает историю коммитов для самостоятельного выбора последнего. Он отправляет запрос создания анализа без `commitId` и `commitHash`, а выбор последнего коммита выполняет сервер.

### 3.3. Разделение ответственности

Внутренняя реализация должна разделять как минимум следующие обязанности:

- обработка команд и параметров;
- HTTP-клиент и сериализация контрактов;
- аутентификация и безопасное хранение токена;
- конфигурация;
- разрешение идентификаторов и имён объектов;
- форматирование и сохранение вывода;
- обработка ошибок и формирование кодов завершения.

Конкретные классы, интерфейсы и дерево каталогов не предписываются этим документом. Структура должна оставаться простой и не создавать абстракции без практической необходимости.

### 3.4. Автоматизируемость

Каждая команда должна иметь предсказуемый результат, стабильные коды завершения и возможность работы без интерактивных вопросов, если все необходимые параметры переданы явно. Интерактивный режим предназначен для удобства пользователя, но не должен быть обязательным для CI/CD.

### 3.5. Кроссплатформенность

Нельзя использовать платформенно-зависимые пути, команды оболочки или механизмы хранения секретов без изолированного платформенного адаптера. Различия ОС должны быть скрыты за единым интерфейсом приложения.

## 4. Грамматика команд и интерфейс пользователя

### 4.1. Общая грамматика

Основная форма команды:

``` text
netscope [global-options] <command-group> <action> [resource] [arguments] [options]
```

CLI использует предметные группы команд. Группа определяет область системы (`system`, `auth`, `github`, `bot`, `projects`, `commits`, `analyses`, `admin`, `rules`), действие – операцию над ней. Для административных функций обязателен отдельный префикс `admin`.

Основные соглашения:

- `list` – получение коллекции;
- `get` – получение одного объекта или подробной информации;
- `create` – создание объекта;
- `update` – изменение объекта;
- `delete` – удаление объекта;
- `run` / `sync` – запуск операции;
- `auth` – аутентификация и локальная сессия;
- `connect` / `disconnect` – управление внешней интеграцией;
- `status` – получение состояния интеграции или сессии.

Команда `netscope --help` и справка для каждой группы/команды являются обязательной частью интерфейса. Справка должна показывать назначение команды, синтаксис, обязательные параметры, доступные опции и примеры. `netscope --version` выводит версию клиента. Необходимо поддерживать стандартные варианты `-h` и `--help`, если они не конфликтуют с библиотекой разбора аргументов.

### 4.2. Авторизация и текущий профиль

``` bash
netscope auth register
netscope auth login "User"
netscope auth logout
netscope auth status
netscope auth me
netscope auth username update "NewName"
netscope auth password change
```

`auth register` запрашивает имя пользователя и пароль. Пароль вводится скрыто; повторный ввод для подтверждения допустим. `auth login` принимает имя пользователя позиционным аргументом, пароль запрашивает скрыто.

Для автоматизированного сценария:

``` bash
netscope auth login Admin --password-stdin
```

При использовании `--password-stdin` пароль считывается из стандартного потока ввода. CLI не должен отображать, журналировать или сохранять пароль в конфигурации. Поддержка `--password <value>` запрещена: пароль не должен передаваться как аргумент командной строки из-за риска его раскрытия через историю оболочки, список процессов и диагностические журналы.

Единственные допустимые способы передачи пароля в CLI:

1.  скрытый интерактивный ввод;
2.  явный `--password-stdin`.

Это правило применяется к входу, регистрации и смене пароля. Для `auth password change` пароль текущей учётной записи и новый пароль запрашиваются скрыто; в автоматизированном режиме значения читаются из stdin в документированном порядке. CLI не должен добавлять флаги `--password`, `--current-password` или `--new-password`.

`auth logout` удаляет локально сохранённый токен и не изменяет учётную запись на сервере. `auth status` сообщает о наличии локальной сессии и проверяет её через `GET /api/auth/me`. `auth me` выводит профиль текущего пользователя.

`auth username update` вызывает `PUT /api/auth/me/username`. `auth password change` вызывает `PUT /api/auth/me/password`. После успешной смены имени или пароля API возвращает новый JWT; CLI должен заменить сохранённый токен новым значением.

### 4.3. Проекты

``` bash
netscope projects list
netscope projects get 4
netscope projects get "CourseProject"
netscope projects get "https://github.com/owner/repo"
netscope projects create --name "CourseProject" --repo-url "https://github.com/owner/repo"
netscope projects update 4 --name "CourseProject v2" --repo-url "https://github.com/owner/repo"
netscope projects delete 4

netscope admin projects list
netscope admin projects list --owner 12
```

Команды обеспечивают полный доступ к операциям `ProjectsController`:

- `list` – список текущего пользователя;
- `admin projects list` – все проекты для пользователя с ролью `Admin` (запрос `GET /api/projects?all=true`);
- `admin projects list --owner <ownerId>` – проекты конкретного владельца через endpoint владельца;
- `get` – получение проекта по селектору `{projectSelector}`: числовой ID, точное имя или GitHub URL репозитория (`netscope projects get <projectSelector>`). Разрешение селектора, проверка однозначности и доступа выполняются на backend; CLI не выполняет локальный поиск;
- `create` – создание проекта;
- `update` – изменение имени и URL репозитория;
- `delete` – удаление проекта.

Для `create` и `update` обязательны оба параметра: `--name` и `--repo-url`. CLI передаёт полный DTO `UpdateProjectDto` в соответствии с контрактом API и не выполняет частичное обновление через предварительный `GET`.

Удаление проекта требует интерактивного подтверждения. В автоматизированном режиме обязателен `--yes`.

### 4.4. Коммиты

``` bash
netscope commits list <projectSelector>
netscope commits get <projectSelector> <commitSelector>
netscope commits create <projectSelector> --url "https://github.com/owner/repo/commit/abcdef1"
```

`<projectSelector>` обязателен и принимает числовой ID, точное имя или GitHub URL репозитория. `<commitSelector>` принимает числовой ID, полный или короткий hash, точное сообщение (Message) или GitHub URL коммита. Селектор коммита всегда разрешается в контексте выбранного проекта. Разрешение селекторов, проверка однозначности и доступа выполняются на backend; CLI не выполняет локальный поиск и не выбирает первое совпадение.

- `list` – пагинированная история коммитов проекта;
- `get` – коммит по селектору в контексте проекта;
- `create` – регистрация коммита по обязательной HTTPS-ссылке GitHub.

Для `create` обязателен `--url` вида `https://github.com/{owner}/{repo}/commit/{sha}`. CLI передаёт URL, а остальные данные (hash, дата, сообщение) backend получает из GitHub. Команды изменения и удаления коммита не добавляются, поскольку соответствующие операции отсутствуют в текущем API.

### 4.5. Анализы

``` bash
netscope analyses run <projectSelector>
netscope analyses run <projectSelector> --commit <commitSelector>
netscope analyses run <projectSelector> --wait

netscope analyses list <projectSelector>
netscope analyses list <projectSelector> --commit <commitSelector>
netscope analyses list-all [--project <ID>] [--status <Pending|Running|Completed|Failed>] [--all] [--page N] [--page-size N]
netscope analyses latest <projectSelector>
netscope analyses get <projectSelector> <analysisId>
netscope analyses get-by-id <analysisId>
netscope analyses delete <projectSelector> <analysisId> [-y|--yes]
netscope analyses delete-by-id <analysisId> [-y|--yes]
netscope analyses clear-failed <projectSelector> [-y|--yes]
netscope analyses export <analysisId> [--group flat|by-file|by-rule] [--severity ...] [--analyzer ...] [--rule ...] [--exclude ...] [--no-meta] [--compact] [--out <PATH>]
```

- `run` – постановка анализа в очередь;
- `list` – история анализов проекта (при указании `--commit` – только выбранного коммита);
- `list-all` – глобальный список анализов (`GET /api/analyses`) с фильтрами по проекту, статусу, флагом `--all` (Admin) и пагинацией (`pageSize` 1..100);
- `latest` – последний анализ проекта с полными результатами;
- `get` / `get-by-id` – конкретный анализ проекта или анализ по глобальному ID;
- `delete` / `delete-by-id` / `clear-failed` – удаление терминального анализа (`Completed` / `Failed`) или очистка ошибочных анализов проекта (в неинтерактивном режиме обязателен `--yes`; активный анализ отклоняется сервером с `409 ANALYSIS_IN_PROGRESS`);
- `export` – экспорт замечаний анализа в JSON-формат, полностью совместимый с NetScope Desktop (`{ meta?, findings | files | rules }`). При указании `--out <PATH>` файл сохраняется в UTF-8 без BOM; если одновременно указан `--output json`, в `stdout` выводится `{ "status": "exported", "analysisId": ..., "path": ... }`.

### 4.5.1. Сводная панель (`dashboard`)

``` bash
netscope dashboard [--all]
```

Запрашивает `GET /api/dashboard/overview` (с `?all=true` при `--all` для `Admin`) и выводит общие счётчики проектов, анализов и замечаний, а также таблицы `RecentProjects` и `RecentAnalyses` (либо `DashboardOverviewDto` в режиме `--output json`).

`<projectSelector>` обязателен для операций с анализами и принимает числовой ID, точное имя или GitHub URL репозитория. `<commitSelector>` принимает числовой ID, полный или короткий hash, точное сообщение (Message) или GitHub URL коммита. `list` поддерживает пагинацию. Для `get` обязательны `analysisId` и `<projectSelector>`.

### 4.6. Выбор коммита для анализа

Параметр `--commit` необязателен и принимает единый `{commitSelector}`.

- Если параметр отсутствует, CLI отправляет `POST /api/projects/{projectSelector}/analyses` без селектора коммита; backend выбирает последний коммит проекта по `CommitDate DESC, Id DESC`.
- Если параметр указан, CLI использует commit-scoped маршрут `POST /api/projects/{projectSelector}/commits/{commitSelector}/analyses` и передаёт селектор как есть.
- Селектор коммита принимает числовой ID, полный или короткий hash, точное сообщение (Message) или GitHub URL коммита.

Тип селектора, неоднозначность (например, короткий hash или сообщение, совпавшие с несколькими коммитами) и проверка доступа определяются исключительно на backend. При неоднозначности backend возвращает `409`; CLI не выполняет локальный поиск, не выбирает первое совпадение и не распознаёт тип селектора самостоятельно.

### 4.7. Анализы конкретного коммита

Помимо project-level сценария CLI предоставляет доступ к endpoint-ам уровня коммита через флаг `--commit`:

``` bash
netscope analyses run <projectSelector> --commit <commitSelector>
netscope analyses list <projectSelector> --commit <commitSelector>
netscope analyses get <projectSelector> <analysisId> --commit <commitSelector>
```

Эти команды используют:

- `POST /api/projects/{projectSelector}/commits/{commitSelector}/analyses`;
- `GET /api/projects/{projectSelector}/commits/{commitSelector}/analyses`;
- `GET /api/projects/{projectSelector}/commits/{commitSelector}/analyses/{analysisId}`.

Они нужны для полного покрытия API и сценариев, где пользователь уже работает с конкретным коммитом. Для обычного запуска анализа проекта предпочтителен `analyses run` без `--commit`, использующий project-level endpoint.

### 4.8. Ожидание завершения анализа

``` bash
netscope analyses run 4 --wait
netscope analyses run "CourseProject" --wait --output result.json
```

Без `--wait` CLI выводит сведения о поставленной в очередь задаче и завершает команду после получения ответа API.

С `--wait` CLI после получения `202 Accepted` и идентификатора анализа периодически запрашивает состояние задачи. Интервал опроса по умолчанию – 10 секунд. Ожидание заканчивается при статусе `Completed` или `Failed`.

`Ctrl+C` прекращает локальное ожидание и завершает процесс с кодом `130`, но не отменяет серверную задачу. В MVP отдельная команда или флаг отмены анализа не предусматривается, поскольку соответствующая операция не описана в текущем API.

### 4.9. GitHub-интеграция пользователя

``` bash
netscope github status
netscope github connect
netscope github disconnect
```

- `status` вызывает `GET /api/auth/me/github`;
- `connect` запрашивает GitHub Personal Access Token скрытым интерактивным вводом и отправляет его через `PUT /api/auth/me/github`;
- `disconnect` вызывает `DELETE /api/auth/me/github`.

GitHub PAT является секретом. CLI не должен принимать PAT как обычный аргумент командной строки, выводить его, сохранять в пользовательском конфигурационном файле или включать в логи. В документируемом MVP для PAT используется скрытый интерактивный ввод. Возможность передачи PAT через stdin отдельно не утверждается этим стандартом.

### 4.9.1. Интеграция с Telegram-ботом

``` bash
netscope bot link
netscope bot status
netscope bot notifications enable
netscope bot notifications disable
netscope bot unlink [-y|--yes]
```

- `link` вызывает `POST /api/auth/me/bot/link-token` (`201 Created`): выводит одноразовый токен, срок действия, `deepLink` (если настроен `BOT_USERNAME`) и команду `/start <токен>`.
- `status` вызывает `GET /api/auth/me/bot` (`200 OK`): показывает текущее состояние привязки Bot-аккаунта.
- `notifications enable` / `notifications disable` вызывают `PUT /api/auth/me/bot/notifications` (`200 OK`) с `{ "isEnabled": true|false }`.
- `unlink [-y|--yes]` вызывает `DELETE /api/auth/me/bot` (`204 No Content`): в интерактивном режиме запрашивает подтверждение, в неинтерактивном требует `--yes`.

### 4.10. Синхронизация GitHub

``` bash
netscope projects sync 4
# Выполняет POST /api/projects/{projectSelector}/github/sync; использует PAT, сохранённый на backend (CLI не получает PAT).
```

Команда вызывает `POST /api/projects/{projectSelector}/github/sync`. Используется GitHub PAT владельца проекта, уже сохранённый на backend. CLI не получает PAT владельца проекта и не реализует обход GitHub API самостоятельно.

Команда выводит поля `GitHubSyncResultDto`: `added`, `skipped`, `alreadyCurrent`, `historyClassification`. Конфликты синхронизации, отсутствие/истечение PAT, ошибки доступа и ограничения GitHub API отображаются на основании `ProblemDetails`.

### 4.11. Администрирование

Административные команды обязательно располагаются под пространством имён `netscope admin`. CLI не должен смешивать административные операции с пользовательскими командами верхнего уровня.

``` bash
netscope admin users list
netscope admin users get 12
netscope admin users update 12 --username "new-name"
netscope admin users role set 12 --role-id 2
netscope admin users delete 12

netscope admin projects list
netscope admin projects list --owner 12
```

Поддерживаемые операции:

- `admin users list` – пагинированный список пользователей;
- `admin users get <id>` – пользователь по ID;
- `admin users update <id> --username <name>` – изменение имени пользователя;
- `admin users role set <id> --role-id <roleId>` – изменение роли;
- `admin users delete <id>` – удаление пользователя;
- `admin projects list` – список всех проектов через `GET /api/projects?all=true`;
- `admin projects list --owner <ownerId>` – проекты выбранного владельца через `GET /api/projects/owner/{ownerId}`.

Все эти команды требуют JWT и роль `Admin` на стороне backend. CLI может скрывать или помечать административные команды в справке для пользователя без роли Admin, но серверная авторизация остаётся единственным механизмом контроля доступа. При `403` CLI выводит понятное сообщение.

Удаление пользователя требует подтверждения; в автоматизированном режиме обязателен `--yes`. CLI должен явно показывать ограничения backend: нельзя удалить самого себя, последнего администратора и пользователя, у которого есть проекты. Изменение роли самого себя запрещено backend; защита последнего администратора также выполняется сервером.

### 4.12. Проверка состояния API

``` bash
netscope system health
```

Команда вызывает публичный `GET /health` и сообщает доступность API и результат health check. HTTP `503` считается неуспешной проверкой и возвращает ненулевой exit code.

### 4.13. Справка и глобальные параметры

``` bash
netscope --help
netscope projects --help
netscope admin --help
netscope admin users --help
netscope --version
```

Справка верхнего уровня должна перечислять все группы команд и кратко объяснять их назначение. Справка вложенной группы показывает команды только соответствующей области. Все команды должны иметь примеры, корректно отражающие обязательные параметры.

Глобальные параметры:

- `--api-url <url>` – переопределение базового URL API;
- `--output <table|json|path>` – формат или файл результата;
- `--no-color` – отключение цветного оформления;
- `--quiet` – подавление необязательных сообщений;
- `--verbose` – подробная диагностика без раскрытия секретов;
- `--help`, `--version`.

### 4.14. Удаление и подтверждение опасных операций

Для удаления проекта, пользователя и отвязки Bot-аккаунта (`netscope bot unlink`) интерактивный режим должен запрашивать подтверждение с указанием объекта. В автоматизированном режиме подтверждение задаётся явным `--yes`; без него операция завершается безопасной ошибкой. Удаление коммита, анализа и GitHub-репозитория не поддерживается, поскольку соответствующие endpoint-ы отсутствуют.

## 5. Разрешение объектов по селекторам

### Поддерживаемые значения

`projectSelector` принимает положительный числовой ID, точное имя проекта или GitHub URL репозитория.

`commitSelector` принимает положительный числовой ID, полный или короткий hash, точное сообщение (`Message`) либо GitHub URL конкретного коммита. Коммит всегда разрешается в контексте выбранного проекта. Глобальный поиск коммитов запрещён.

### Передача селектора в одном сегменте пути

CLI использует единый route-safe формат:

- положительные числовые ID передаются без кодирования;
- все остальные значения кодируются как `sel_<base64url>`, где payload – UTF-8 исходной строки, закодированный в Base64URL без завершающих `=`;
- Base64URL использует `-` вместо `+` и `_` вместо `/`;
- кодируются имена, hash, сообщения коммитов и GitHub URL. Это позволяет передавать `/`, `%`, `?`, `#`, пробелы и кириллицу в рамках одного route-сегмента;
- CLI выполняет кодирование централизованно через `SelectorPath`; команды не должны самостоятельно формировать или экранировать селекторы.

Backend распознаёт `sel_`, декодирует значение ровно один раз и передаёт исходный селектор существующей логике разрешения. Декодированное значение не должно повторно интерпретироваться как служебный префикс. Старый формат `url_<base64url>` сохраняется на Backend для обратной совместимости с прежними клиентами; новый CLI его не формирует.

### Правила разрешения

1.  CLI не выполняет локальный поиск, fuzzy-сопоставление и не выбирает первое совпадение.
2.  Тип селектора (ID, имя, hash, Message, URL), поиск кандидатов и неоднозначность определяет Backend.
3.  При неоднозначности Backend возвращает `409`, а CLI отображает серверную ошибку.
4.  Проверка доступа к проекту и коммиту выполняется Backend; кодирование селектора не предоставляет дополнительных прав.
5.  Коммит разрешается только внутри выбранного проекта. Одинаковые сообщения в разных проектах не смешиваются.
6.  Пустой селектор отклоняется до отправки запроса. Положительные десятичные ID передаются как числа без знака; остальные непустые значения рассматриваются как строковые селекторы.

## 6. REST API и контракты

### 6.1. Общие правила HTTP

- Использовать HTTPS для удалённых окружений, если не доступен, то http. Разработка локальная, страшного ничего нет.
- Формат запросов и ответов – JSON.
- Защищённые операции передают `Authorization: Bearer <token>`.
- `POST /api/auth/login` является публичной операцией и не требует JWT.
- Обрабатывать ошибки API как `ProblemDetails` (RFC 9457), включая расширения `code`, `traceId` и, при валидации, `errors`.
- Учитывать `Retry-After` при ответе `429`.
- Не выводить токен, пароль и чувствительные заголовки в логи или сообщения об ошибках.
- Использовать тайм-ауты и `CancellationToken` для HTTP-операций.

### 6.2. Основные endpoint-ы

| Назначение CLI           | HTTP-метод и маршрут                                           | Результат                                   |
|--------------------------|----------------------------------------------------------------|---------------------------------------------|
| Вход                     | `POST /api/auth/login`                                         | `AuthResponseDto`, содержащий `accessToken` |
| Текущий пользователь     | `GET /api/auth/me`                                             | `UserDto`                                   |
| Список проектов          | `GET /api/projects`                                            | `PagedResultDto<ProjectDto>`                |
| Проект по селектору      | `GET /api/projects/{projectSelector}`                          | `ProjectDto`                                |
| Список коммитов проекта  | `GET /api/projects/{projectSelector}/commits`                  | `PagedResultDto<CommitDto>`                 |
| Коммит проекта           | `GET /api/projects/{projectSelector}/commits/{commitSelector}` | `CommitDto`                                 |
| История анализов проекта | `GET /api/projects/{projectSelector}/analyses`                 | `PagedResultDto<AnalysisSummaryDto>`        |
| Последний анализ проекта | `GET /api/projects/{projectSelector}/analyses/latest`          | `AnalysisDto`                               |
| Анализ проекта по ID     | `GET /api/projects/{projectSelector}/analyses/{analysisId}`    | `AnalysisDto`                               |
| Запуск анализа проекта   | `POST /api/projects/{projectSelector}/analyses`                | `202 Accepted`, `AnalysisDto`, `Location`   |
| Проверка сервиса         | `GET /health`                                                  | `200` или `503`                             |

Существующие операции уровня коммита сохраняются как часть API:

- `POST /api/projects/{projectSelector}/commits/{commitSelector}/analyses`;
- `GET /api/projects/{projectSelector}/commits/{commitSelector}/analyses`;
- `GET /api/projects/{projectSelector}/commits/{commitSelector}/analyses/{analysisId}`.

Для стандартного пользовательского сценария предпочтительны project-level endpoint-ы: они позволяют запускать анализ проекта без предварительного получения ID последнего коммита.

### 6.3. Полное покрытие REST API командами CLI

Актуальный корневой `swagger.json` содержит **61 операцию** (13 контроллеров: **46** пользовательских/административных JWT-операций и **15** служебных операций `/api/integrations/bot/*` под `BotApiKey`, плюс публичный `GET /health`):
- **41 пользовательская/административная операция (JWT)** полностью покрыта командами CLI;
- **11 служебных операций `/api/integrations/bot/*` (`BotApiKey`)** предназначены исключительно для процесса `clients/Bot` и намеренно не экспонируются в CLI.

| HTTP | Endpoint | Команда CLI |
|------|----------|-------------|
| `POST` | `/api/auth/register` | `netscope auth register` |
| `POST` | `/api/auth/login` | `netscope auth login <username>` |
| `GET` | `/api/auth/me` | `netscope auth me; netscope auth status` |
| `PUT` | `/api/auth/me/username` | `netscope auth username update <username>` |
| `PUT` | `/api/auth/me/password` | `netscope auth password change` |
| `GET` | `/api/auth/me/github` | `netscope github status` |
| `PUT` | `/api/auth/me/github` | `netscope github connect` |
| `DELETE` | `/api/auth/me/github` | `netscope github disconnect` |
| `POST` | `/api/auth/me/bot/link-token` | `netscope bot link` |
| `GET` | `/api/auth/me/bot` | `netscope bot status` |
| `PUT` | `/api/auth/me/bot/notifications` | `netscope bot notifications enable/disable` |
| `DELETE` | `/api/auth/me/bot` | `netscope bot unlink [-y|--yes]` |
| `GET` | `/api/admin/users` | `netscope admin users list` |
| `GET` | `/api/admin/users/{id}` | `netscope admin users get <id>` |
| `PUT` | `/api/admin/users/{id}` | `netscope admin users update <id>` |
| `PUT` | `/api/admin/users/{id}/role` | `netscope admin users role set <id>` |
| `DELETE` | `/api/admin/users/{id}` | `netscope admin users delete <id>` |
| `GET` | `/api/projects` | `netscope projects list; netscope admin projects list` |
| `GET` | `/api/projects/{projectSelector}` | `netscope projects get <projectSelector>` |
| `GET` | `/api/projects/owner/{ownerId}` | `netscope admin projects list --owner <ownerId>` |
| `POST` | `/api/projects` | `netscope projects create` |
| `PUT` | `/api/projects/{projectSelector}` | `netscope projects update <projectSelector>` |
| `DELETE` | `/api/projects/{projectSelector}` | `netscope projects delete <projectSelector>` |
| `POST` | `/api/projects/{projectSelector}/github/sync` | `netscope projects sync <projectSelector>` |
| `GET` | `/api/projects/{projectSelector}/commits` | `netscope commits list <projectSelector>` |
| `GET` | `/api/projects/{projectSelector}/commits/{commitSelector}` | `netscope commits get <projectSelector> <commitSelector>` |
| `POST` | `/api/projects/{projectSelector}/commits` | `netscope commits create <projectSelector>` |
| `POST` | `/api/projects/{projectSelector}/commits/{commitSelector}/analyses` | `netscope analyses run <projectSelector> --commit <commitSelector>` |
| `GET` | `/api/projects/{projectSelector}/commits/{commitSelector}/analyses` | `netscope analyses list <projectSelector> --commit <commitSelector>` |
| `GET` | `/api/projects/{projectSelector}/commits/{commitSelector}/analyses/{analysisId}` | `netscope analyses get <projectSelector> <analysisId> --commit <commitSelector>` |
| `GET` | `/api/projects/{projectSelector}/analyses` | `netscope analyses list <projectSelector>` |
| `GET` | `/api/projects/{projectSelector}/analyses/latest` | `netscope analyses latest <projectSelector>` |
| `GET` | `/api/projects/{projectSelector}/analyses/{analysisId}` | `netscope analyses get <projectSelector> <analysisId>` |
| `POST` | `/api/projects/{projectSelector}/analyses` | `netscope analyses run <projectSelector>` |
| `GET` | `/api/projects/{projectSelector}/rules` | `netscope projects rules list <PROJECT_SELECTOR>` |
| `GET` | `/api/projects/{projectSelector}/rules/{ruleId}` | `netscope projects rules get <PROJECT_SELECTOR> <RULE_ID>` |
| `PUT` | `/api/projects/{projectSelector}/rules/{ruleId}` | `netscope projects rules enable/disable/configure <PROJECT_SELECTOR> <RULE_ID>` |
| `GET` | `/api/rules/{ruleId}` | `netscope rules get <RULE_ID>` |
| `GET` | `/api/dashboard/overview` | `netscope dashboard [--all]` |
| `GET` | `/api/analyses` | `netscope analyses list-all` |
| `GET` | `/api/analyses/{analysisId}` | `netscope analyses get-by-id <ANALYSIS_ID>; netscope analyses export <ANALYSIS_ID>` |
| `DELETE` | `/api/analyses/{analysisId}` | `netscope analyses delete-by-id <ANALYSIS_ID>` |
| `DELETE` | `/api/projects/{projectSelector}/analyses/{analysisId}` | `netscope analyses delete <PROJECT_SELECTOR> <ANALYSIS_ID>` |
| `DELETE` | `/api/projects/{projectSelector}/analyses?status=Failed` | `netscope analyses clear-failed <PROJECT_SELECTOR>` |
| `GET` | `/api/analysis-results/{resultId}` | `netscope analyses results get <RESULT_ID>` |
| `QUERY` | `/api/analyses/{analysisId}/results` | `netscope analyses results query <ANALYSIS_ID>` |

`GET /health` доступен дополнительно через `netscope system health`, но не входит в число 61 операции Swagger (`46` JWT + `15` `BotApiKey`). `GET /swagger` и `GET /swagger/v1/swagger.json` являются служебными маршрутами документации API и не требуют пользовательских CLI-команд.

Глобальный каталог правил отдельным endpoint-ом `GET /api/rules` не предоставляется. CLI поддерживает получение глобального правила по ID (`GET /api/rules/{ruleId}`), а также список и настройки правил в контексте проекта. Не следует трактовать наличие `rules get` как наличие глобального списка правил.

**Актуальные особенности API:**
- `GET /api/projects` и `GET /api/projects/owner/{ownerId}` поддерживают серверную пагинацию (`--page` / `--page-size`) и возвращают `PagedResultDto<ProjectDto>`.
- `GET /api/rules` отсутствует. Добавление каталога глобальных правил требует подтверждённого сценария просмотра правил вне проекта и согласования API-контракта.
- Операция отмены анализа не входит в текущий API. Её нельзя добавлять до определения корректной семантики отмены фоновой задачи и поддержки отмены самими анализаторами.

### 6.4. Контракт запуска анализа проекта

`POST /api/projects/{projectSelector}/analyses` принимает `CreateProjectAnalysisDto`:

- `commitId` – ID конкретного коммита;
- `commitHash` – полный хэш или поддерживаемый API префикс хэша;
- отсутствие обоих полей – выбор последнего коммита сервером.

Передавать оба селектора одновременно нельзя: API возвращает `400`. Неоднозначный префикс хэша приводит к `409` с кодом `COMMIT_HASH_AMBIGUOUS`. Если в проекте нет коммитов, API возвращает `404` с кодом `NO_COMMITS_IN_PROJECT`. Если анализ выбранного коммита уже выполняется или ожидает выполнения, API возвращает `409` с кодом `ANALYSIS_ALREADY_QUEUED`.

Успешная постановка задачи возвращает `202 Accepted`, `AnalysisDto` и заголовок `Location`. `202` означает, что задача принята, но не означает, что анализ завершён.

### 6.5. История и результаты анализа

`GET /api/projects/{projectSelector}/analyses` возвращает пагинированный список кратких `AnalysisSummaryDto`, отсортированный сервером по `CreatedAt DESC, Id DESC`. Краткая запись содержит идентификатор анализа, сведения о коммите, статус, временные отметки и сообщение об ошибке; подробный массив `results` в ней отсутствует.

`GET /api/projects/{projectSelector}/analyses/latest` и `GET /api/projects/{projectSelector}/analyses/{analysisId}` возвращают полный `AnalysisDto` с результатами. Если анализов нет, latest endpoint возвращает `404` (`ANALYSIS_NOT_FOUND`). Если указанный анализ не принадлежит проекту, API также не раскрывает его и возвращает `404`.

### 6.6. Пагинация

Для пагинируемых коллекций Backend использует:
- `page` – по умолчанию `1`;
- `pageSize` – по умолчанию `20`;
- минимальное значение каждого параметра – `1`;
- фактический максимум `pageSize` – `100`;
- ответ `PagedResultDto<T>` с `items`, `totalCount`, `page`, `pageSize`.

CLI обязан сохранять метаданные пагинации и предоставлять пользователю возможность получить последующие страницы. Нельзя молча выдавать первую страницу за полный список. Поиск, фильтрация, сортировка и ограничение выборки выполняются Backend.

**Endpoint-specific исключение:** `AnalysisResultsQueryDto` использует `pageSize` по умолчанию `50` (допустимый диапазон `1..100`). CLI передаёт `pageSize`, только если пользователь явно задал его; значение по умолчанию применяет Backend.

`GET /api/projects` и `GET /api/projects/owner/{ownerId}` возвращают `PagedResultDto<ProjectDto>` и поддерживают параметры `--page` / `--page-size`.

### 6.7. Повторные запросы и устойчивость

- Безопасные идемпотентные `GET`-запросы могут повторяться при временных сетевых ошибках с ограниченным числом попыток и задержкой.
- `POST` запуска анализа нельзя автоматически повторять после неопределённого сетевого сбоя: сервер мог принять задачу, даже если клиент не получил ответ. Сначала необходимо проверить состояние через доступные API-операции либо сообщить пользователю о неопределённом результате.
- Для `429` учитывать `Retry-After`.
- Для `401` сообщать о необходимости повторной авторизации; автоматическое бесконечное обновление токена не допускается.
- Для `403`, `404`, `409` отображать понятное сообщение с сохранением машиночитаемого кода API.

## 7. Аутентификация и хранение токена

### 7.1. Получение токена

CLI выполняет вход через `POST /api/auth/login`, отправляя `LoginDto` с `username` и `password`. Полученный `AuthResponseDto.accessToken` сохраняется в системном хранилище учётных данных.

Пароль:

- вводится скрыто в интерактивном терминале;
- либо считывается из stdin при явном `--password-stdin`;
- не принимается через аргумент `--password`;
- не сохраняется локально;
- не попадает в логи, трассировки, диагностические сообщения или историю команд.

### 7.2. Системное хранилище

Используется защищённое хранилище учётных данных ОС:

| ОС      | Целевой механизм                                                |
|---------|-----------------------------------------------------------------|
| Windows | Windows Credential Manager                                      |
| Linux   | Secret Service API через доступное системное хранилище секретов |
| macOS   | Keychain                                                        |

Токен не хранится в `appsettings.json`, пользовательском `config.json`, `.env`, обычном текстовом файле, аргументах процесса или переменных окружения.

Если безопасное системное хранилище недоступно, CLI должен сообщить об этом и завершить сохранение сессии ошибкой. Переход к открытому хранению токена запрещён. Допустимость работы без сохранения токена (одноразовая сессия) может быть реализована отдельно, но не должна приводить к его записи в открытый файл.

### 7.3. Жизненный цикл сессии

- `auth status` показывает состояние локальной авторизации.
- Перед защищёнными запросами CLI использует сохранённый Bearer-токен.
- При `401 Unauthorized` CLI сообщает о необходимости повторного входа и не повторяет защищённый запрос бесконечно.
- `auth logout` удаляет токен из системного хранилища.
- Токен не должен попадать в вывод `--output json`.

## 8. Конфигурация

Конфигурация поддерживает три источника со следующим приоритетом (от высшего к низшему):

1.  Аргументы командной строки.
2.  Переменные окружения.
3.  Пользовательский конфигурационный файл.
4.  Значения по умолчанию.

### 8.1. Расположение конфигурационного файла

Целевые пути:

| ОС      | Путь                                                 |
|---------|------------------------------------------------------|
| Windows | `%APPDATA%/NetScope/config.json`                     |
| Linux   | `~/.config/netscope/config.json`                     |
| macOS   | `~/Library/Application Support/NetScope/config.json` |

Пример:

``` json
{
  "Api": {
    "BaseUrl": "https://localhost:5001"
  },
  "Output": {
    "Format": "table"
  }
}
```

Это пример структуры конфигурации, а не утверждение о текущем адресе развёрнутого API. Конкретный URL задаётся пользователем для своего окружения.

### 8.2. Переменные окружения

Для CI/CD и временного переопределения настроек применяется префикс `NETSCOPE_`. Минимально предусматривается:

- `NETSCOPE_API_BASE_URL` – базовый URL API;
- `NETSCOPE_OUTPUT_FORMAT` – формат вывода по умолчанию (`table` или `json`).

Секреты аутентификации не должны передаваться через обычные переменные окружения. Для пароля используется `--password-stdin`, для уже полученного JWT – системное хранилище учётных данных.

### 8.3. Проверка конфигурации

До выполнения HTTP-запроса CLI проверяет корректность базового URL и обязательных параметров команды. Отсутствие конфигурации не должно приводить к неявному запросу на неизвестный сервер. Сообщение об ошибке должно указывать, какой параметр необходимо настроить.

## 9. Формат вывода и сохранение в файл

### 9.1. Форматы

В MVP поддерживаются:

- `table` – табличное представление для человека, используется по умолчанию;
- `json` – структурированный вывод для скриптов и других программ.

### 9.2. Семантика `--output`

`--output` принимает либо имя формата, либо путь к файлу. Эти режимы различаются по значению аргумента:

| Пример                 | Поведение                               |
|------------------------|-----------------------------------------|
| `--output table`       | Вывести таблицу в консоль               |
| `--output json`        | Вывести JSON в консоль                  |
| `--output result.txt`  | Записать табличное представление в файл |
| `--output result.json` | Записать JSON в файл                    |

Без `--output` результат выводится в консоль в формате `table`.

При указании пути формат определяется по расширению:

- `.txt` – `table`;
- `.json` – `json`.

Неизвестное расширение должно приводить к понятной ошибке. CLI не должен молча выбирать формат.

### 9.3. Потоки stdout и stderr

- `stdout` предназначен для результата команды.
- `stderr` предназначен для диагностических сообщений, предупреждений и ошибок.
- При `--output json` в `stdout` выводится только валидный JSON, без рамок Spectre.Console, прогресс-индикаторов, приветствий и поясняющего текста.
- При записи результата в файл содержимое записывается в указанный файл; сообщения о ходе операции и ошибках остаются в `stderr`.
- JSON должен быть стабильным по структуре и пригодным для машинной обработки. Следует сериализовать публичный результат операции, не добавляя нестабильные декоративные поля.

### 9.4. Запись файла

CLI должен сообщать об ошибках доступа, невозможности создать каталог, конфликте с каталогом вместо файла и других ошибках записи. Нельзя сообщать об успешном сохранении до фактического завершения записи.

## 10. Интерактивный и автоматизированный режимы

CLI должен определять доступность интерактивного терминала и не запускать обязательные запросы ввода в автоматизированном окружении.

Интерактивный режим может использовать:

- скрытый ввод пароля;
- выбор проекта при неоднозначном имени;
- подтверждение опасной операции;
- прогресс ожидания анализа.

Автоматизированный режим:

- требует явных параметров, если без них невозможно выполнить команду;
- не выбирает проект или другой объект произвольно;
- не запрашивает подтверждение через интерактивный prompt;
- возвращает стабильный ненулевой exit code при неоднозначности или недостающих данных;
- поддерживает `--password-stdin`;
- поддерживает JSON в stdout и запись результата в файл.

## 11. Обработка ошибок и коды завершения

CLI преобразует технические ошибки в понятные сообщения, сохраняя исходный HTTP-статус и API `code`, когда они доступны. Текст `detail` от сервера не следует считать безопасным для безусловного вывода в лог: чувствительные значения должны быть отфильтрованы.

Стабильные коды завершения процесса:

|   Код | Значение                                                                            |
|------:|-------------------------------------------------------------------------------------|
|   `0` | Команда успешно выполнена                                                           |
|   `1` | Непредвиденная внутренняя ошибка CLI                                                |
|   `2` | Некорректные аргументы, конфигурация или неоднозначный ввод                         |
|   `3` | Ошибка аутентификации (`401`)                                                       |
|   `4` | Недостаточно прав (`403`)                                                           |
|   `5` | Запрошенный ресурс не найден (`404`)                                                |
|   `6` | Конфликт операции (`409`)                                                           |
|   `7` | Ошибка взаимодействия с API: сеть, недоступность сервера или неподдерживаемый ответ |
|   `8` | Анализ завершился со статусом `Failed`                                              |
| `130` | Выполнение прервано пользователем (`Ctrl+C`)                                        |

Для прочих HTTP-ошибок CLI использует общий код `7`, если ошибка не относится к более конкретной категории. В сообщении сохраняются HTTP-статус и машиночитаемый API-код.

Успешное получение `202 Accepted` без `--wait` считается успешным выполнением команды запуска: задача поставлена в очередь, поэтому exit code равен `0`. При `--wait` результат `Completed` даёт `0`, `Failed` – `8`.

## 12. Безопасность

Обязательные требования:

- проверять HTTPS-сертификаты штатными средствами платформы; отключение проверки сертификата в production запрещено;
- не выводить пароль, JWT, GitHub PAT и заголовок `Authorization`;
- не принимать пароль и GitHub PAT обычными аргументами командной строки;
- пароль принимать только скрытым интерактивным вводом или через `--password-stdin`; GitHub PAT в MVP вводить скрыто интерактивно;
- не сохранять секреты в конфигурации, логах и файлах результата;
- не включать секреты в исключения и диагностические дампы;
- применять системное хранилище токенов;
- соблюдать серверные ограничения доступа к проектам;
- не выполнять автоматические повторные `POST`-запросы запуска анализа после неопределённого сетевого результата;
- не обходить `429` и `Retry-After` агрессивными повторными запросами.

## 13. Тестирование

Тесты CLI должны проверять как пользовательское поведение, так и соблюдение REST-контракта.

Минимальные группы тестов:

1.  **Разбор команд:** грамматика `action object`, обязательные параметры, ID/имя проекта, `--commit`, `--wait`, `--output`.
2.  **Разрешение проекта:** точное совпадение, отсутствие совпадений, несколько совпадений, интерактивный выбор и отказ от произвольного выбора в автоматизированном режиме.
3.  **HTTP-клиент:** корректные маршруты, методы, query-параметры, JSON-тела, Bearer-токен, обработка отмены и тайм-аутов.
4.  **Контракты DTO:** сериализация и десериализация `ProjectDto`, `CommitDto`, `AnalysisDto`, `AnalysisSummaryDto`, `PagedResultDto<T>`, `CreateProjectAnalysisDto`, `AuthResponseDto`, `ProblemDetails`.
5.  **Анализ проекта:** запрос без селектора коммита, запрос с ID, запрос с hash, обработка `202`, `Location`, `409`, `404`.
6.  **Ожидание:** опрос каждые 10 секунд, переходы `Pending`/`Running`/`Completed`/`Failed`, прерывание через `Ctrl+C` без отмены серверной задачи.
7.  **Аутентификация и профиль:** регистрация, скрытый ввод, `--password-stdin`, отсутствие поддержки `--password`, обновление токена после смены имени/пароля, сохранение/чтение/удаление токена через абстракцию системного хранилища.
8.  **GitHub:** получение статуса интеграции, скрытый ввод PAT, подключение/отключение, синхронизация проекта и обработка ошибок GitHub API.
9.  **Администрирование:** все команды `admin users` и `admin projects`, проверка параметров, пагинации, подтверждения удаления и обработки `403`.
10. **Полнота API:** контрактный тест/реестр соответствия, подтверждающий наличие CLI-команды для каждой поддерживаемой операции REST API.
11. **Вывод:** таблица по умолчанию, JSON в stdout, JSON и table в файлы, ошибки расширения и файловой системы, чистый stdout в JSON-режиме.
12. **Exit codes:** проверка соответствия всех основных классов ошибок документированным кодам.
13. **Безопасность:** отсутствие секретов в логах, выводе, исключениях и конфигурационных файлах.

HTTP-клиент должен тестироваться с подменяемым `HttpMessageHandler` или эквивалентной тестовой транспортной абстракцией. Тесты не должны требовать работающего production API или реальной учётной записи.

Интеграционные проверки с backend должны подтверждать совместимость с действующим OpenAPI-контрактом. При изменении API необходимо обновлять соответствующие контрактные тесты CLI.

## 14. Сборка и распространение

CLI публикуется независимо от backend. Пользователь конечной сборки не должен устанавливать .NET Runtime или .NET SDK.

Целевой способ публикации – self-contained deployment для поддерживаемых RID Windows, Linux и macOS. При необходимости Native AOT может оцениваться отдельно, но не является требованием этого стандарта.

Готовые сборки распространяются через GitHub Releases отдельного публичного репозитория CLI либо другого согласованного публичного канала. Репозиторий исходного кода остаётся в монорепозитории `CourseProject` в `clients/Cli`; внешний репозиторий публикации не должен становиться вторым независимым источником реализации.

Конкретные RID, формат архивов/инсталляторов, подпись артефактов, автоматизация релизов и политика версионирования определяются в отдельном плане реализации и выпуска.


**Итог аудита 6 декабря 2026 года:** в проверенных файлах репозитория не обнаружены готовые профили `.pubxml` и CI/CD workflow для публикации self-contained артефактов. Это требование остаётся невыполненным до появления воспроизводимых publish-команд/профилей и проверки готовых артефактов на целевых ОС. Рекомендуемые целевые RID (`win-x64`, `linux-x64`, `osx-arm64`) должны быть подтверждены как фактически поддерживаемые перед фиксацией матрицы релиза.

## 15. Совместимость и эволюция

- CLI следует актуальному REST/OpenAPI-контракту backend.
- Изменения DTO и маршрутов должны сопровождаться проверкой совместимости.
- Необязательные неизвестные JSON-поля должны игнорироваться, если это не нарушает обязательную семантику контракта.
- Отсутствие обязательного поля, неизвестное обязательное значение enum или несовместимый тип должны приводить к контролируемой ошибке контракта, а не к некорректному результату.
- CLI не должен самостоятельно угадывать новую семантику API. Команды не должны заявлять операции, отсутствующие в REST API; если функция нужна Desktop и CLI, сначала согласуется расширение backend-контракта.
- Необходимость поддержки нескольких версий API рассматривается отдельно, когда появится подтверждённый сценарий.

## 16. Текущее состояние и ограничения исходных материалов

**Актуальное состояние на 13 декабря 2026 года:**

- CLI реализован в `clients/Cli` (`.NET 10` / `Spectre.Console`) и содержит **9 групп команд** (`system`, `auth`, `github`, `bot`, `projects`, `commits`, `analyses`, `admin`, `rules`).
- Покрытие публичного API: **46/46** пользовательских/административных JWT-операций из актуального `swagger.json` (+ `GET /health` через `netscope system health`). 15 служебных операций `/api/integrations/bot/*` (`BotApiKey`) предназначены исключительно для `clients/Bot` и не экспонируются в CLI.
- `GET /api/projects` и `GET /api/projects/owner/{ownerId}` возвращают пагинированный `PagedResultDto<ProjectDto>` (`--page` / `--page-size`).
- Автогенерация DTO контролируется `clients/Cli/Api/Contracts/Generate-ApiModels.ps1 -OpenApiFile swagger.json -Check` (без contract drift).
- Unit-тесты `tests/NetScope.Cli.Tests`: **336/336 passed** (включая `BotCommandsTests`, `ProjectsCommandsTests`, `AdminCommandsTests`, `PasswordInputTests`, `AnalysesExportCommandTests`).
- Smoke-проверки `tests/test_cli.ps1`: **116/116 passed** (включая команды этапа 5: `dashboard`, `analyses list-all/delete/delete-by-id/clear-failed/export`, а также `auth login --password-stdin` и `projects rules`).
- Установщики: кроссплатформенные скрипты установки/удаления в `installers/` (`cli_installer.ps1`, `cli_installer.sh`, `cli_uninstaller.ps1`, `cli_uninstaller.sh`) и тесты установщиков в `installers/tests/`.

## 17. Функциональный паритет Desktop и критерии полноты

CLI и Desktop являются разными клиентскими интерфейсами одной системы. Они должны предоставлять одинаковый набор доступных пользовательских возможностей, если соответствующая возможность обеспечена backend API. CLI не обязан копировать визуальные паттерны Desktop, но не должен исключать операции только потому, что консольный интерфейс отличается от графического.

Критерии приёмки функционального паритета:

1.  Каждая операция из таблицы полного покрытия REST API имеет реализованную и документированную CLI-команду.
2.  Все операции управления профилем, GitHub-интеграцией, проектами, коммитами и анализами доступны обычному пользователю в пределах его прав.
3.  Все административные операции доступны в группе `netscope admin ...` и защищены серверной ролью `Admin`.
4.  `netscope --help` перечисляет все верхнеуровневые группы, а вложенная справка раскрывает полный набор команд и параметров.
5.  Не существует endpoint-ов из поддерживаемого API, для которых отсутствует пользовательский сценарий CLI, кроме явно перечисленных служебных маршрутов Swagger.
6.  Нельзя считать операцию реализованной только потому, что существует HTTP-клиент или DTO: должна существовать доступная команда, обработка ошибок и тесты её поведения.
7.  Добавление новой операции в REST API требует обновления матрицы покрытия, справки CLI и тестов полноты.
8.  Команды CLI не обходят backend и не дублируют серверные правила авторизации, валидации, синхронизации GitHub, выбора коммита, очереди и анализа.

Если Desktop в будущем получит пользовательскую функцию, которой нет в текущем REST API, сначала требуется расширить и согласовать backend API. CLI не должен реализовывать эту функцию прямым доступом к БД или внутренним сервисам backend.

------------------------------------------------------------------------

## 18. Решения, оставленные на этап реализации

Следующие детали намеренно не закрепляются этим стандартом и должны быть определены без нарушения утверждённых принципов:

- точное дерево каталогов, классы и интерфейсы;
- конкретные версии NuGet-пакетов в рамках совместимости с .NET 10;
- короткие псевдонимы параметров и точный синтаксис дополнительных параметров пагинации;
- точные форматы интерактивных форм регистрации, подключения GitHub PAT и изменения профиля;
- дополнительные варианты селекторов и их совместимость при расширении REST API; текущая передача выполняется через `sel_<base64url>`.
- точная реализация системного хранилища на Linux и поведение в headless-среде без Secret Service;
- конкретные RID и форматы поставки;
- схема логирования и диагностический уровень детализации без раскрытия секретов;
- версия API и стратегия поддержки нескольких версий, если такая потребность появится.

Любое решение на этапе реализации, затрагивающее грамматику команд, безопасность, REST-контракт, прямой доступ к данным или границы ответственности, требует отдельного согласования.

------------------------------------------------------------------------

## 19. Источники и связанные документы

Стандарт подготовлен с учётом следующих материалов проекта:

- `docs/Технический регламент.md` – общая архитектура, ограничения клиентов, REST API, авторизация, проекты, коммиты, анализы и клиентские сценарии;
- `docs/Исполнительное резюме.md` – целевой статус CLI, стек .NET 10 / Spectre.Console, расположение и дистрибуция клиентов;
- `swagger.json` – актуальный снимок OpenAPI (**61 операция**, 13 контроллеров);

Документ фиксирует согласованные требования к CLI. Он не заменяет технический регламент backend, OpenAPI-контракт или отдельный план реализации.
