# План расширения анализаторов и настройки правил NetScope

**Статус:** реализован (Этапы А.1–А.2 и Б.1–Б.3 выполнены и проверены)  
**Дата подготовки:** 13 декабря 2026 года  
**Затрагиваемые компоненты:** `src/Backend` (Domain, Application, Infrastructure, Api), `src/Analyzers/*`, `clients/Desktop`, `clients/Cli`, `clients/Bot` (синхронизация контрактов), `tests/*`  
**Связанные документы:** `docs/Технический регламент.md`, `docs/architecture/database-analyzer-isolation.md`, `docs/plans/netscope_desktop.md`, `docs/CLI-Technical-Standard.md`

---

## 1. Цели и архитектурные ограничения

Цель плана – повысить практическую ценность статического анализа в NetScope для повседневной разработки на C#/.NET, ASP.NET Core, EF Core, PostgreSQL и WPF за счёт:
1. Внедрения проектной настройки параметров и уровня критичности правил (`Configuration` и `SeverityOverride`) с пересмотром слишком шумных порогов по умолчанию (`CSHARP001`, `CSHARP002`).
2. Расширения четырёх существующих анализаторов (`CSharpAnalyzer`, `SecurityAnalyzer`, `SqlAnalyzer`, `DatabaseAnalyzer`) на 22 прикладных правила, включая стандартные синтаксические и control-flow диагностики Roslyn без запуска `dotnet build`.
3. Сохранения полной обратной совместимости с существующими клиентами (`CLI`, `Bot`, `Desktop`), принципа Backend-first и модели изоляции `ADR-001` (без `dotnet build`, без `Assembly.LoadFrom` в процессе Backend, Zero Shared Code для `Database.Runner`).

### Обязательные ограничения
- **Никаких старых миграций не редактировать:** все изменения БД оформляются новыми аддитивными миграциями EF Core.
- **Сохранение схемы `ProjectRuleSettings`:** таблица `ProjectRuleSettings` уже содержит поля `IsEnabled`, `SeverityOverride` (`Severity?`) и `Configuration` (`string?`) – переделывать её схему не требуется.
- **Сохранение обратной совместимости `PUT /api/projects/{projectSelector}/rules/{ruleId}`:** вызов только с `{ "isEnabled": true/false }` не должен сбрасывать ранее сохранённые `SeverityOverride` и `Configuration`.
- **Синхронизация контрактов OpenAPI:** после изменений API обновляется корневой `swagger.json` и проверяется отсутствие contract drift (`Generate-ApiModels.ps1 -Check` для CLI/Bot и `npm run api:check` для Desktop).

---

## 2. Этап А – Настройки правил, диагностические поля и пороги `CSHARP001` / `CSHARP002`

### 2.1. Диагностические поля результатов анализа
Расширить модель результата двумя необязательными полями (аддитивно, без поломки существующих клиентов):
- `ColumnNumber` (`int?`) – номер столбца (1-based), если анализатор его определяет;
- `DiagnosticCode` (`string?`, `MaxLength(64)`) – исходный код диагностики компилятора/движка (например, `"CS1002"`, `"CS0161"`, `"IDE0028"`), когда `AnalysisResult.RuleId` ссылается на родительское правило-категорию (`CSHARP009`, `CSHARP010` и т.п.).

Затрагиваемые артефакты:
- `Domain/Entities/AnalysisResult.cs`, `Infrastructure/Data/Configurations/AnalysisResultConfiguration.cs`, миграция EF Core `AddAnalysisResultDiagnosticFields`;
- `Application/Analyzers/AnalyzerFinding.cs`, `Application/DTOs/AnalysisDto.cs` (`AnalysisResultDto`), маппинг во всех контроллерах и `AnalysisService`.

### 2.2. Проектная конфигурация правил (`Configuration` и `SeverityOverride`)
Ввести в `Application/Analyzers/` реестр схем и значений по умолчанию `RuleConfigurationCatalog` (единый источник правды по поддерживаемым параметрам, типам, диапазонам валидации и дефолтам для каждого кода правила).

#### Контракт REST API (`ProjectRulesController`, `ProjectRuleService`)
- **`ProjectRuleDto`** дополняется полями:
  - `severityOverride` (`Severity?`) – проектное переопределение критичности;
  - `effectiveSeverity` (`Severity`) – итоговый уровень (`severityOverride ?? defaultSeverity`);
  - `configuration` (`JsonElement?`) – сохранённый JSON-объект проектных переопределений (или `null`);
  - `defaultConfiguration` (`JsonElement?`) – значения параметров по умолчанию из `RuleConfigurationCatalog` (или `null`, если правило не параметризуется);
  - `effectiveConfiguration` (`JsonElement?`) – объединённый результат (`defaultConfiguration` + `configuration`).
- **`UpdateProjectRuleDto`** дополняется необязательными полями:
  - `isEnabled` (`bool`, обязателен, как и ранее);
  - `severityOverride` (`Severity?`, опционально);
  - `resetSeverityOverride` (`bool`, по умолчанию `false` – при `true` очищает `SeverityOverride` в `null`);
  - `configuration` (`JsonElement?`, опционально – валидируется по схеме правила в `RuleConfigurationCatalog`; при неизвестном ключе, неверном типе или выходе за допустимые границы возвращается `400 VALIDATION_FAILED`);
  - `resetConfiguration` (`bool`, по умолчанию `false` – при `true` очищает `Configuration` в `null`).
- Если `severityOverride` / `configuration` не переданы и соответствующий флаг `reset*` равен `false`, существующее значение в БД сохраняется без изменений.

#### Конвейер выполнения (`AnalyzerContext`, `AnalysisService`)
- В `AnalysisService` загрузка `rules` и `projectSettings` переносится **до** запуска цикла по `IAnalyzer`.
- `AnalyzerContext` получает:
  - `IReadOnlySet<string> DisabledRuleCodes` (отключённые глобально или на уровне проекта правила – анализаторы могут не тратить время на их вычисление);
  - `IReadOnlyDictionary<string, JsonElement> RuleConfigurations` (эффективные настройки правил для текущего проекта) и типизированный хэлпер чтения параметров с fallback на дефолты.
- После получения `AnalyzerFinding` от анализаторов `AnalysisService` по-прежнему фильтрует `IsActive` / `IsEnabled`, применяет `SeverityOverride` (а если не задан – берёт `finding.Severity` или `rule.DefaultSeverity` по текущей политике) и сохраняет `ColumnNumber` и `DiagnosticCode`.

### 2.3. Пересмотр порогов и параметров существующих правил

| Код | Текущее поведение | Новое поведение по умолчанию | Параметры `Configuration` и ограничения |
| --- | --- | --- | --- |
| `CSHARP001` | `MaxLines = 500` (все строки) | `maxLines = 800`, без учёта пустых строк и комментариев, пропуск автогенерируемых файлов (`*.g.cs`, `*.Designer.cs`, `// <auto-generated`) | `maxLines` (`int`, 50..10000, по умолчанию `800`); `ignoreBlankAndComments` (`bool`, по умолчанию `true`); `ignoreGeneratedFiles` (`bool`, по умолчанию `true`) |
| `CSHARP002` | `MaxLines = 50` (все строки) | `maxLines = 90`, без учёта пустых строк и комментариев | `maxLines` (`int`, 10..2000, по умолчанию `90`); `ignoreBlankAndComments` (`bool`, по умолчанию `true`) |
| `SEC001` | Зашитый список плейсхолдеров | Без изменения базовой логики | `additionalPlaceholders` (`string[]`, по умолчанию `[]`); `excludedPaths` (`string[]`, glob-паттерны, по умолчанию `[]`) |
| `SEC002` | Зашитый список плейсхолдеров | Без изменения базовой логики | `additionalPlaceholders` (`string[]`, по умолчанию `[]`); `excludedPaths` (`string[]`, по умолчанию `[]`) |

### 2.4. Поддержка в клиентах (Этап А)
- **Desktop (`clients/Desktop`):**
  - перегенерация `src/types/generated/api.g.ts` (`npm run api:generate`);
  - в `ProjectDetailPage` (вкладка «Правила») и `RulesPage` (модалка «Настроить правила»): кнопка «Настроить» для правила с модалкой редактирования `SeverityOverride` (выпадающий список `По умолчанию / Info / Warning / Error / Critical`), параметров `Configuration` (числовые поля, чекбоксы, списки строк по `defaultConfiguration`) и кнопкой «Сбросить по умолчанию»;
  - отображение `ColumnNumber` (`filePath:lineNumber:columnNumber`) и `DiagnosticCode` (если заданы) в `AnalysisResultsPanel` и `FindingDrawer`.
- **CLI (`clients/Cli`):**
  - перегенерация `NetScopeApiModels.g.cs` (`Generate-ApiModels.ps1`);
  - расширение `ProjectRulesOutput` (вывод `EffectiveSeverity` и наличия кастомной конфигурации);
  - добавление команды `netscope projects rules configure <projectSelector> <ruleId>` с опциями `--severity <LEVEL>`, `--reset-severity`, `--config <JSON>`, `--reset-config` (с сохранением прежних `enable`/`disable`).
- **Bot (`clients/Bot`):**
  - перегенерация `NetScopeApiModels.g.cs` (`Generate-ApiModels.ps1 -Check`), без изменения логики команд.

### 2.5. Критерии приёмки Этапа А
- Пороги `CSHARP001` (`800`) и `CSHARP002` (`90`) работают с `ignoreBlankAndComments: true`; кастомное значение `maxLines` на уровне проекта реально меняет срабатывание анализатора.
- `SeverityOverride` и `Configuration` сохраняются в `ProjectRuleSettings`, валидируются на сервере (`400 VALIDATION_FAILED` на некорректный ввод), не затираются при простом переключении `isEnabled` и сбрасываются по запросу.
- Все тесты (`Backend.Tests`, `CSharpAnalyzer.Tests`, `SecurityAnalyzer.Tests`, `NetScope.Cli.Tests`, `NetScope.Bot.Tests`, `clients/Desktop` Vitest) зелёные.

---

## 3. Этап Б – Расширение существующих анализаторов (+22 правила)

На этом этапе добавляются **22 новых прикладных правила** (новые записи в `AnalysisRules` с `Id = 25..46` через `AnalysisRuleConfiguration` и миграцию EF Core `AddExpandedAnalyzerRules`). Одновременно заполняются осмысленные русскоязычные `Description` для новых и существующих правил.

### 3.1. CSharpAnalyzer (+11 правил: `CSHARP003`–`CSHARP013`)

| Id | Код | Название | Уровень по умолчанию | Что проверяет | Параметры `Configuration` (по умолчанию) |
| --- | --- | --- | --- | --- | --- |
| 25 | `CSHARP003` | Async Void Method | `Warning` | Объявление `async void` вне обработчиков событий (исключения не перехватываются вызывающим кодом) | `ignoreEventHandlers: true` *(пропуск методов с сигнатурой `(object sender, ...Args e)`)* |
| 26 | `CSHARP004` | Sync Over Async | `Warning` | Блокирующие вызовы `.Result`, `.Wait()`, `.GetAwaiter().GetResult()` (риск deadlock и исчерпания ThreadPool) | `onlyInsideAsyncMethods: true`, `allowInMain: true` |
| 27 | `CSHARP005` | Empty Catch Block | `Warning` | Пустые блоки `catch { }` без логирования, обработки и повторного `throw` | `allowCommentOnly: false`, `ignoredExceptions: []` |
| 28 | `CSHARP006` | Deep Nesting | `Warning` | Чрезмерная глубина вложенности `if`/`else`/`for`/`foreach`/`while`/`do`/`switch`/`try`/`lock` | `maxDepth: 4` (`2..15`) |
| 29 | `CSHARP007` | High Cyclomatic Complexity | `Warning` | Высокая цикломатическая сложность метода (ветвления, циклы, `case`, `catch`, `&&`, `\|\|`, `?:`, `??`) | `maxComplexity: 15` (`5..100`) |
| 30 | `CSHARP008` | Too Many Parameters | `Warning` | Слишком большое число параметров у метода | `maxParameters: 6` (`2..30`), `ignoreConstructors: false` |
| 31 | `CSHARP009` | Roslyn Syntax Errors | `Error` | Синтаксические ошибки компилятора C# из `SyntaxTree.GetDiagnostics()` (например, `CS1002` «Требуется `;`», `CS1513` «Требуется `}`») | `includeWarnings: false` |
| 32 | `CSHARP010` | Roslyn Control Flow Diagnostics | `Warning` | Диагностики потока управления из in-memory `CSharpCompilation` со ссылками базового .NET Runtime и строгим белым списком кодов (без NuGet и без `dotnet build`): `CS0161` (не все пути возвращают значение), `CS0162` (недостижимый код), `CS0168`/`CS0219` (неиспользуемые локальные переменные), `CS1998` (`async` без `await`) | `enabledDiagnosticIds: ["CS0161", "CS0162", "CS0168", "CS0219", "CS1998"]` |
| 33 | `CSHARP011` | Collection Initialization Simplification | `Info` | Упрощение инициализации коллекций (`new List<T>()`, `new Dictionary<K,V>()`, `Array.Empty<T>()` → `[]`, AST-аналог `IDE0028`/`IDE0300`) | `targetCSharpVersion: 12` (`12..14`) |
| 34 | `CSHARP012` | Too Many Constructor Dependencies | `Warning` | Избыточное число параметров в конструкторе класса (включая primary constructors) – признак нарушения SRP | `maxDependencies: 7` (`3..30`) |
| 35 | `CSHARP013` | Missing CancellationToken | `Info` | `async`-метод возвращает `Task`/`Task<T>` и не принимает параметр `CancellationToken` | `ignorePrivateMethods: true`, `ignoreInterfaces: false` |

#### Технические требования к `CSHARP009` и `CSHARP010`
- Все диагностики Roslyn заполняют `LineNumber`, `ColumnNumber` и `DiagnosticCode` (например, `CS1002`, `CS0161`).
- Для `CSHARP010`:
  - `CSharpCompilation` собирается в памяти из распарсенных `SyntaxTree` репозитория и базовых BCL-сборок текущего .NET 10 runtime (`System.Private.CoreLib`, `System.Runtime`, `System.Collections`, `System.Linq`, `System.Console`, `System.Threading.Tasks`);
  - в результаты попадают **только** диагностики из `enabledDiagnosticIds` (по умолчанию `CS0161`, `CS0162`, `CS0168`, `CS0219`, `CS1998`); ошибки отсутствующих внешних типов (`CS0246`, `CS0103` и т.п.) отбрасываются;
  - для `CS0161` критичность результата может быть `Error` (при отсутствии `SeverityOverride`), для остальных – `Warning`;
  - предусмотрена защита по времени/отмене (`CancellationToken`) и от сбоя разбора отдельных файлов.

### 3.2. SecurityAnalyzer (+4 правила: `SEC006`–`SEC009`)

| Id | Код | Название | Уровень по умолчанию | Что проверяет | Параметры `Configuration` (по умолчанию) |
| --- | --- | --- | --- | --- | --- |
| 36 | `SEC006` | Unsafe Deserialization | `Critical` | Использование `BinaryFormatter`, `SoapFormatter`, `NetDataContractSerializer`, `LosFormatter`, `ObjectStateFormatter`, а также `TypeNameHandling.All` / `Auto` / `Objects` / `Arrays` в `Newtonsoft.Json` | – |
| 37 | `SEC007` | Process Command Injection | `Error` | Передача динамически формируемой строки (интерполяция, конкатенация, `string.Format`, локальная переменная) в `Process.Start(...)` или `ProcessStartInfo.Arguments` / `FileName` | `ignoreConstantFileName: false` |
| 38 | `SEC008` | Weak Random for Security | `Warning` | Использование `new Random()` или `Random.Shared` в методах/переменных, имена которых указывают на криптографический контекст (вместо `RandomNumberGenerator`) | `sensitiveKeywords: ["token", "secret", "key", "password", "salt", "otp", "nonce"]` |
| 39 | `SEC009` | HTTP Instead of HTTPS | `Warning` | Строковые литералы с незашифрованным `http://` (с исключением локальных и стандартных XML-namespace хостов) | `allowedHosts: ["localhost", "127.0.0.1", "0.0.0.0", "schemas.microsoft.com", "www.w3.org", "schemas.xmlsoap.org"]` |

### 3.3. SqlAnalyzer (+4 правила: `SQL003`–`SQL006`)

| Id | Код | Название | Уровень по умолчанию | Что проверяет | Параметры `Configuration` (по умолчанию) |
| --- | --- | --- | --- | --- | --- |
| 40 | `SQL003` | DELETE/UPDATE Without WHERE | `Critical` | SQL-команды `DELETE FROM ...` и `UPDATE ... SET ...` без предложения `WHERE` в строковых запросах (`ExecuteSqlRaw`, `ExecuteSqlInterpolated`, `CommandText`) | `allowTruncate: false` |
| 41 | `SQL004` | Premature Materialization | `Warning` | Вызов `.ToList()`, `.ToListAsync()`, `.ToArray()`, `.ToArrayAsync()` в цепочке до `.Where()`, `.OrderBy()`, `.OrderByDescending()`, `.Take()`, `.Skip()`, `.FirstOrDefault()` | – |
| 42 | `SQL005` | Sync DB Call in Async Method | `Warning` | Синхронные вызовы `SaveChanges()`, `ToList()`, `First()`, `FirstOrDefault()`, `Single()`, `SingleOrDefault()`, `Any()`, `Count()`, `Find()` внутри `async`-методов при обращении к EF-контексту / `DbSet` / `IQueryable` | `methodNames: ["SaveChanges", "ToList", "First", "FirstOrDefault", "Single", "SingleOrDefault", "Any", "Count", "Find"]` |
| 43 | `SQL006` | SaveChanges in Loop | `Warning` | Вызов `SaveChanges()` или `SaveChangesAsync()` внутри циклов `for`, `foreach`, `while`, `do` вместо пакетного сохранения после цикла | – |

### 3.4. DatabaseAnalyzer и Database.Runner (+3 правила: `DB06`–`DB08`)

| Id | Код | Название | Уровень по умолчанию | Что проверяет | Параметры `Configuration` (по умолчанию) |
| --- | --- | --- | --- | --- | --- |
| 44 | `DB06` | Unbounded String Column | `Info` | Строковое свойство (`string`) сущности без `[MaxLength]`, `[StringLength]` и без `.HasMaxLength(...)` (приводит к неограниченному `text`/`nvarchar(max)`) | `ignorePropertyNames: ["Description", "Content", "Payload", "ErrorMessage", "Configuration", "Message", "Recommendation"]` |
| 45 | `DB07` | Cascade Delete Warning | `Info` | Выявление каскадного удаления (`DeleteBehavior.Cascade`) во внешних ключах сущности | `onlyExplicitCascade: false`, `ignoreEntities: []` |
| 46 | `DB08` | Foreign Key Type Mismatch | `Error` | Несоответствие базового CLR-типа свойства внешнего ключа типу соответствующего первичного ключа главной сущности (с учётом `Nullable<T>`, например `int` vs `int?` – допустимо, `int` vs `long` или `string` – ошибка) | – |

#### Требования к контракту `DatabaseAnalyzer` ↔ `Database.Runner`
- Сохранить Zero Shared Code (`ADR-001`): изменения синхронно вносятся в `DatabaseAnalyzerInputDocument.cs` (`DatabaseAnalyzer`) и `AnalysisInputContract.cs` (`Database.Runner`), а также в `docs/architecture/schemas/database-analyzer-input-v1.schema.json`.
- В `ConfigurationDto` добавить необязательное поле `ruleConfigurations` (`Dictionary<string, JsonElement>?`) для передачи параметров `DB06`–`DB08` внутрь контейнера и расширить список `SupportedRules` / дефолтный `EnabledRules` до `DB01`–`DB08`.
- Убедиться, что `RoslynMetadataExtractor` извлекает `MaxLength` (из `[MaxLength]`, `[StringLength]`, `.HasMaxLength(...)`), `DeleteBehavior` (включая признак явной настройки) и CLR-тип свойств PK/FK.
- После изменений пересобрать контейнер `database-analyzer-build` (`docker compose build database-analyzer-build`) и обновить `SchemaConformityTests` и `DatabaseRulesEngineTests`.

### 3.5. Критерии приёмки Этапа Б
- Все 22 новых правила зарегистрированы в `AnalysisRules` (`Id = 25..46`) и видны в `GET /api/projects/{projectSelector}/rules`, Desktop и CLI.
- Для каждого из 22 правил написаны позитивные (ожидаемое срабатывание) и негативные (отсутствие ложного срабатывания) тесты в соответствующем тестовом проекте (`CSharpAnalyzer.Tests`, `SecurityAnalyzer.Tests`, `SqlAnalyzer.Tests`, `DatabaseAnalyzer.Tests`, `DatabaseAnalyzer.Runner.Tests`).
- `DatabaseAnalyzer` и `Database.Runner` проходят `SchemaConformityTests` и `CapabilitiesNegotiationTests`, контейнер `netscope-database-analyzer:latest` собирается и работает с `--network none`.
- Все существующие тесты решения, клиентов (`NetScope.Cli.Tests`, `NetScope.Bot.Tests`, `clients/Desktop` Vitest) и проверки OpenAPI (`OpenApiContractIntegrationTests`, `Generate-ApiModels.ps1 -Check`, `npm run api:check`) зелёные.

---

## 4. Этап В – Перспективное развитие (обзорно, детализация позже)

После завершения Этапов А и Б и оценки результатов на реальных репозиториях отдельно будет принято решение по следующим направлениям:
- **`ProjectAnalyzer` (5-й статический анализатор, `AnalyzerType.Project`):** офлайновая проверка `.sln`, `.csproj`, `Directory.Build.props` и `appsettings*.json` (дублирующиеся `PackageReference`, рассинхрон версий NuGet между проектами решения, отключённый `<Nullable>enable</Nullable>`, циклические/битые `<ProjectReference>`, битый JSON и дубликаты ключей в конфигах).
- **Опциональный `BuildAnalyzer` (изолированная сборка):** отдельный выключаемый по умолчанию режим для запуска `dotnet build` / NuGet Audit в изолированном контейнере там, где нужен полный анализ nullable `CS86xx` и проверка собираемости решения.

---

## 5. Осознанно исключено из текущего плана

Чтобы не раздувать сложность и избежать высокого уровня ложных срабатываний, в ближайшие этапы **не включаются**:
- `Magic Numbers` и запрет `#pragma warning disable` / `[SuppressMessage]` (высокий шум на реальном коде);
- общий эвристический поиск `N+1` без полного межпроцедурного семантического анализа и правило `AsNoTracking` (ложные срабатывания на обычных коллекциях и изменяемых сущностях);
- `Path Traversal`, эвристики хранения паролей и настроек загрузки файлов (требуют taint/data-flow анализа);
- `DB10` (угадывание бизнес-уникальности) и `DB11` (concurrency token);
- `ArchitectureAnalyzer` (зависимости слоёв) и отдельный XAML-анализатор.

---

## 6. Порядок реализации и проверки

1. **Этап А.1 (Backend + БД):** `ColumnNumber`/`DiagnosticCode` (миграция), `RuleConfigurationCatalog`, проброс `Configuration` и `SeverityOverride` в `ProjectRuleService`, `ProjectRulesController`, `AnalyzerContext`, `AnalysisService`, обновление `CSHARP001`/`CSHARP002` и `SEC001`/`SEC002`, обновление `swagger.json`, тесты `Backend.Tests`, `CSharpAnalyzer.Tests`, `SecurityAnalyzer.Tests`.
2. **Этап А.2 (Клиенты):** синхронизация DTO в CLI/Bot/Desktop, UI редактирования параметров и `SeverityOverride` в Desktop, команда `netscope projects rules configure` в CLI, отображение `ColumnNumber`/`DiagnosticCode`, тесты `NetScope.Cli.Tests`, `NetScope.Bot.Tests`, `clients/Desktop` Vitest.
3. **Этап Б.1 (`CSharpAnalyzer`):** правила `CSHARP003`–`CSHARP013` + тесты.
4. **Этап Б.2 (`SecurityAnalyzer` + `SqlAnalyzer`):** правила `SEC006`–`SEC009` и `SQL003`–`SQL006` + тесты.
5. **Этап Б.3 (`DatabaseAnalyzer` + `Database.Runner` + миграция каталога):** правила `DB06`–`DB08`, JSON-контракт, миграция `AddExpandedAnalyzerRules` (`Id = 25..46`), пересборка `database-analyzer-build`, обновление `swagger.json`, DTO и документации (`docs/Технический регламент.md`, `docs/Исполнительное резюме.md`, `README.md`).

### Обязательные команды проверки на каждом шаге
```powershell
dotnet test CourseProject.slnx
dotnet test tests/NetScope.Cli.Tests/NetScope.Cli.Tests.csproj
dotnet test tests/NetScope.Bot.Tests/NetScope.Bot.Tests.csproj
cd clients/Desktop && npm test && npm run build