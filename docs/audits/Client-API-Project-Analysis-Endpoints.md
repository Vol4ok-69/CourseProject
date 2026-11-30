# Client API – Project-level Analysis Endpoints

## 1. Исходное состояние репозитория

На момент начала работы репозиторий находился на ветке `main`, без изменений в индексе. Присутствовали незавершённые изменения предыдущего агента:
- изменённые файлы: `ApiErrorCodes.cs`, `IAnalysisRepository.cs`, `ICommitRepository.cs`, `AnalysisService.cs`, `AnalysisRepository.cs`, `CommitRepository.cs`;
- новые файлы: `AnalysisSummaryDto.cs`, `CreateProjectAnalysisDto.cs`.

Эти изменения были сохранены и продолжены, не перезаписывались.

## 2. Изменения предыдущего агента, уже существовавшие

- Интерфейсы репозиториев расширены методами `GetByProjectIdAsync`, `GetLatestByProjectIdAsync`, `GetByIdForProjectAsync` (analysis) и `GetLatestByProjectIdAsync`, `FindByHashPrefixAsync` (commit).
- Реализации репозиториев содержали SQL-запросы с `AsNoTracking`, пагинацией и сортировкой.
- Сервис `AnalysisService` получил методы-обёртки.
- DTO `AnalysisSummaryDto` и `CreateProjectAnalysisDto` реализованы.
- `ApiErrorCodes` дополнен кодами `COMMIT_HASH_AMBIGUOUS` и `NO_COMMITS_IN_PROJECT`.

## 3. Что было корректно и сохранено

- Существующие репозиторные методы и их SQL-логика сохранены.
- `EnqueueAsync`, advisory locks, дедупликация и фоновый обработчик не изменялись.
- Существующие DTO, endpoint-ы по коммиту и тесты не изменялись по существу (кроме необходимых обновлений делегирующего тестового репозитория и OpenAPI-контрактных тестов).

## 4. Что пришлось исправить и почему

- Добавлен контроллер `ProjectAnalysesController` с четырьмя endpoint-ами.
- В `CommitService` добавлены обёртки `GetByHashAsync`, `FindByHashPrefixAsync`, `GetLatestByProjectIdAsync` для соблюдения слоёв.
- В `DelegatingAnalysisRepository` (тест) добавлены делегирующие методы для новых интерфейсных членов.
- В OpenAPI contract tests обновлены ожидаемые operation count (30) и список операций.
- Регенерирован корневой `swagger.json`.

## 5. Реализованные endpoint-ы

- `GET /api/projects/{projectId}/analyses` — история анализов проекта, `PagedResultDto<AnalysisSummaryDto>`, без загрузки `Results`.
- `GET /api/projects/{projectId}/analyses/latest` — полный `AnalysisDto`, последний анализ по `CreatedAt DESC, Id DESC`.
- `GET /api/projects/{projectId}/analyses/{analysisId}` — полный `AnalysisDto` с проверкой принадлежности проекту.
- `POST /api/projects/{projectId}/analyses` — создание анализа по `CommitId`, `CommitHash` или последнему коммиту, `202 Accepted` с `Location`.

## 6. Изменённые и новые файлы

Новые:
- `src/Backend/Api/Controllers/ProjectAnalysesController.cs`
- `tests/Backend.Tests/ProjectAnalysesControllerTests.cs`

Изменённые:
- `src/Backend/Application/Services/CommitService.cs`
- `src/Backend/Api/Common/ApiErrorCodes.cs` (предыдущий агент)
- `src/Backend/Application/Interfaces/Repositories/IAnalysisRepository.cs` (предыдущий агент)
- `src/Backend/Application/Interfaces/Repositories/ICommitRepository.cs` (предыдущий агент)
- `src/Backend/Application/Services/AnalysisService.cs` (предыдущий агент)
- `src/Backend/Infrastructure/Repository/AnalysisRepository.cs` (предыдущий агент)
- `src/Backend/Infrastructure/Repository/CommitRepository.cs` (предыдущий агент)
- `tests/Backend.Tests/Integration/OpenApiContractIntegrationTests.cs`
- `tests/Backend.Tests/Integration/PostgreSqlCommitAckLossIntegrationTests.cs`
- `swagger.json`

## 7. Авторизация и защита от IDOR

Все endpoint-ы требуют JWT Bearer. Проверка владельца проекта / роли Admin выполняется через `ProjectService.GetByIdAsync` и сравнение `OwnerId`. Анализ по ID проверяется через `GetByIdForProjectAsync`, фильтрующий по `Commit.ProjectId`. Создание анализа проверяет принадлежность коммита проекту.

## 8. Запросы к БД

История использует `AsNoTracking`, фильтрацию по `Commit.ProjectId`, отдельный `CountAsync`, SQL-пагинацию `Skip/Take`, сортировку `CreatedAt DESC, Id DESC`, `Include(Commit)` без `Results`. Последний анализ и получение по ID загружают `Results`, `Commit`, `Project`.

## 9. Результаты тестов

- Backend.Tests: см. результаты запусков владельца (последний целевой прогон ProjectAnalysesControllerTests: Passed 20, Failed 0).
- OpenApiContractIntegrationTests: 13 passed.

## 10. Результаты сборок

- API Release: успешно, 0 ошибок, 0 предупреждений.
- Solution Release: успешно, 0 ошибок, 0 предупреждений.

## 11. OpenAPI и swagger.json

- Четыре новых операции добавлены в спецификацию.
- `swagger.json` синхронизирован с генерируемой спецификацией (тест `RootSwaggerJson_IsSynchronizedWithGeneratedSpec` пройден). Историческое состояние на момент завершения реализации; текущее состояние корневого файла — см. раздел 12.4.

## 12. Невыполненные проверки и известные ограничения

Полный набор тестов решения (включая SqlAnalyzer/CSharpAnalyzer и др.) не запускался отдельно; запускался `Backend.Tests` и сборка всего решения.

## 12.1. Дополнительная проверка и закрытие пробелов

- `CommitRepository.FindByHashPrefixAsync` изменён: удалён `ToLower()` над колонкой `CommitHash`, так как нормализация хэшей гарантирована при записи (`AddAsync`, `SaveSyncBatchAsync`, `AddRangeAsync`). Это позволяет использовать индекс и не меняет поведение.
- Добавлены интеграционные тесты `ProjectAnalysesLocationIntegrationTests` (Location, валидация, отсутствие `Results` в истории).
- Дополнительно проверены маршруты и конфликт `latest` с `{analysisId:int}`.

## 12.2. Устранение замечаний ревью

- Добавлены XML-комментарии ко всем публичным членам `ProjectAnalysesController`; CS1591 устранены.
- CS8625 в `ProjectAnalysesLocationIntegrationTests` устранён корректным получением роли из БД.
- POST `/api/projects/{projectId}/analyses` документирован как `202 Accepted` (атрибуты `ProducesResponseType`).
- Регенерирован `swagger.json`; POST больше не описывается как `200`.
- Уникальный индекс `(ProjectId, CommitHash)` существует в конфигурации EF Core (`CommitConfiguration`); использование индекса при `StartsWith` не доказано через `EXPLAIN`, поэтому об измеренном ускорении не заявляется.
- Сообщение `23505: duplicate key ... IX_Commits_ProjectId_CommitHash` является ожидаемым сценарием теста `PostgreSqlGitHubSyncIntegrationTests` (TR15), проверяющим откат до savepoint.

## 12.3. Фактические HTTP-ответы

Проверено через интеграционные тесты:
- 401: ProblemDetails, `application/problem+json`;
- 403: ProblemDetails, `application/problem+json`;
- 404: ProblemDetails, `application/problem+json`;
- 400/409: ProblemDetails через `ApiProblemDetails` или валидацию модели.

## 12.4. Актуализация на текущую ревизию (документационная сверка)

При сверке действующей документации с исходным кодом без изменения кода подтверждено:

- `ProjectAnalysesController` по-прежнему реализует четыре операции: `GET /api/projects/{projectId}/analyses`, `GET .../analyses/latest`, `GET .../analyses/{analysisId}`, `POST .../analyses`.
- История проекта возвращает `PagedResultDto<AnalysisSummaryDto>` без `results`, сортировка — `CreatedAt DESC, Id DESC`; последний анализ и анализ по ID возвращают полный `AnalysisDto`; создание поддерживает `commitId`, `commitHash` и выбор последнего коммита, успешный ответ — `202 Accepted` с `Location`.
- Корневой `swagger.json` на текущей ревизии содержит 26 операций и **не содержит** четырёх project-level путей: поиск по `swagger.json` не находит `/api/projects/{projectId}/analyses`, `AnalysisSummaryDto` и `CreateProjectAnalysisDto`. Динамически генерируемая спецификация приложения содержит 30 операций, включая эти четыре. Таким образом, утверждение раздела 11 о синхронизации `swagger.json` относится к моменту завершения реализации; текущий корневой файл требует повторной синхронизации вне рамок документационной задачи.
- Разделы 9 и 13 отражают исторические результаты и состояние на момент завершения реализации и в рамках данной сверки не переписывались. Полный набор тестов в рамках документационной задачи не запускался.

## 13. Финальный git status

См. `git status --short`:
- изменены 10 файлов;
- добавлены 4 новых файла (включая отчёт и тесты).
- коммиты не создавались.
