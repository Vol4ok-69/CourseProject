# План реализации настольного клиента NetScope Desktop (`clients/Desktop`)

**Статус:** реализован (Этапы 0–7 выполнены; `npm test`: 31/31, `npm run build`: успешно; `cargo check` заблокирован хостовым TLS `SEC_E_UNTRUSTED_ROOT` на `index.crates.io`)  
**Компоненты:** `clients/Desktop` (основной), `src/Backend` (аддитивные расширения без поломки существующих клиентов)  
**Стек Desktop:** Tauri v2 (Rust 1.94+), React 18, TypeScript 5.7, Vite 6, `lucide-react`  
**Связанные документы:** `docs/Технический регламент.md`, `docs/CLI-Technical-Standard.md`, `docs/plans/Backend_Bot_Integration.md`

---

## 1. Цель и архитектурные границы

Создать полноценный кроссплатформенный настольный клиент **NetScope Desktop** на базе существующего UI-прототипа в `clients/Desktop`, сохранив визуальный стиль (GitHub-подобный интерфейс, светлая/тёмная/системная тема), разбив монолитный `src/App.tsx` на модули и подключив его к реальному REST API Backend.

### Принципы и ограничения
- **Backend-first:** Desktop является тонким REST-клиентом. Вся бизнес-логика, разрешение селекторов, контроль доступа, синхронизация с GitHub и выполнение анализаторов остаются на Backend.
- **Отсутствие прямого доступа к БД и анализаторам:** Desktop не подключается к PostgreSQL и не запускает Docker/Roslyn локально.
- **100% обратная совместимость:** любые новые маршруты и CORS-настройки на Backend носят строго аддитивный характер и не ломают `clients/Cli` и `clients/Bot`.
- **Функциональный паритет с CLI:** Desktop покрывает все пользовательские и административные сценарии (41 JWT-операция + `/health`), включая управление интеграцией с GitHub и Telegram-ботом.

---

## 2. Согласование UI-прототипа с фактическим Backend API

| Элемент прототипа | Фактический контракт Backend | Решение в реализации |
| --- | --- | --- |
| `Severity`: `Critical \| High \| Medium \| Low \| Info` | `Critical \| Error \| Warning \| Info` | Привести типы, бейджи, CSS-классы и фильтры к 4 уровням Backend. |
| Вымышленные поля проекта (`language`, `description`, `visibility`, `branch`) | `ProjectDto`: `id`, `name`, `repoUrl`, `ownerId` + чекпоинты синхронизации | Выводить `owner/repo` из `repoUrl`, ссылку на GitHub, последний статус анализа, ветку/дату последней синхронизации и число запусков (из `GET /api/dashboard/overview`). |
| Отсутствие экрана входа и настройки URL API | JWT Bearer (`POST /api/auth/login`, `/register`), `GET /health` | Добавить экран «Вход / Регистрация», проверку `/health` и настройку `API Base URL` (по умолчанию `http://localhost:5000`). |
| `Account`: поле `displayName`, нет блока Telegram-бота | `PUT /api/auth/me/username`, `PUT /api/auth/me/password` (оба возвращают новый JWT), `/api/auth/me/github`, `/api/auth/me/bot/*` | Убрать `displayName`, обновлять сохранённый JWT после смены имени/пароля, добавить карточку Telegram-бота рядом с GitHub PAT. |
| `UsersPage`: кнопка «Пригласить участника» | `AdminUsersController`: список с пагинацией, `PUT` имени, `PUT` роли (`roleId`), `DELETE` | Заменить приглашение на фактические операции администрирования; скрывать раздел для роли `User`. |
| `FindingDrawer`: кнопка «Открыть расположение» | Проекты анализируются из GitHub | Заменить на «Открыть на GitHub» (`https://github.com/{owner}/{repo}/blob/{commitHash}/{filePath}#L{lineNumber}`) + «Копировать путь». |
| `Rules`: глобальный список правил | `GET/PUT /api/projects/{projectSelector}/rules`, `GET /api/rules/{ruleId}` | Строить вкладку «Правила» внутри проекта и общую сводку отключённых правил на базе проектных правил. |

---

## 3. Дизайн-система: настройка внешнего вида и акцентного цвета

Текущий `src/styles.css` сохраняется как визуальная основа, но жёстко заданные цвета интерактивных элементов (`#fd8c73`, `#1f883d`, градиент аватара и др.) переводятся на единые CSS-токены.

### 3.1. Разделение акцента и семантики
- **Семантические цвета фиксированы** (не зависят от выбранного акцента), чтобы не искажать смысл отчётов:
  - `--red`: `Critical`, `Error`, `Failed`, опасные действия;
  - `--amber`: `Warning`, `Pending`, предупреждения;
  - `--green`: `Completed`, подключённые интеграции.
- **Токены акцента:** `--accent`, `--accent-hover`, `--accent-soft`, `--accent-contrast`. Применяются к ссылкам, активным вкладкам (`--tab-indicator`), фокусу полей ввода, активным фильтрам, основным кнопкам (`.gh-button.primary`), переключателям правил (`.switch.on`), кодам правил и маркерам графа коммитов.

### 3.2. Пресеты акцентного цвета и пользовательский HEX
В разделе «Настройки → Внешний вид» доступны:
1. **Тема:** `Светлая` / `Тёмная` / `Системная` (`netscope.theme`).
2. **Акцентный цвет (`netscope.accent`):** 6 подобранных пресетов (отдельные пары для светлой и тёмной темы с контрастом WCAG AA) + ввод собственного HEX:
   - *Синий (по умолчанию):* light `#0969da` / dark `#2f81f7`;
   - *Изумрудный:* light `#1a7f37` / dark `#3fb950`;
   - *Фиолетовый:* light `#8250df` / dark `#a371f7`;
   - *Оранжевый:* light `#bc4c00` / dark `#f0883e`;
   - *Малиновый:* light `#bf3989` / dark `#db61a2`;
   - *Бирюзовый:* light `#0e7490` / dark `#2dd4bf`;
   - *Свой цвет (HEX):* автоматический расчёт `--accent-soft` и `--accent-hover` через CSS `color-mix(...)` и выбор белого/тёмного `--accent-contrast` по относительной яркости.
3. **Плотность интерфейса (`netscope.density`):** `Стандартная` / `Компактная` (`data-density="compact"` для таблиц анализов и замечаний).
4. **Защита от мерцания (FOUC):** inline-скрипт в `index.html` применяет сохранённые тему, акцент и плотность до монтирования React.

---

## 4. Архитектура Tauri v2, сети и хранения сессии

- **Оболочка:** Tauri v2 (`clients/Desktop/src-tauri`), иконки из `src/assets/netscope-logo-icon.svg`.
- **HTTP-транспорт (адаптивный):**
  - в Tauri-окне — `@tauri-apps/plugin-http` (нативный Rust-клиент, стабильная поддержка HTTP `QUERY`, отсутствие CORS-ограничений WebView);
  - в браузерном dev-режиме (`npm run dev`) — стандартный `fetch`.
- **Внешние ссылки:** `@tauri-apps/plugin-opener` в Tauri и `window.open(..., "_blank", "noopener,noreferrer")` в браузере (для ссылок на GitHub и `deepLink` Telegram-бота).
- **Хранение JWT:** единая абстракция `TokenStorage` (защищённое системное хранилище / store в Tauri + fallback для dev-браузера). Токен не выводится в консоль и не попадает в сообщения об ошибках.
- **Кодирование селекторов:** `src/api/selectorPath.ts` реализует канонический формат NetScope (`sel_<base64url>` для нечисловых селекторов, положительные `int` без изменений).

---

## 5. Поэтапный план реализации

### Этап 0. Аддитивная подготовка Backend (без поломки CLI и Bot)
- **`src/Backend/Api/Common/ApiCorsPolicies.cs`:** добавить `"QUERY"` в `AllowedMethods`.
- **`GET /api/dashboard/overview` (JWT, опциональный `?all=true` для `Admin`):** сводка для главной страницы и карточек проектов за 1 запрос:
  - общие счётчики (`projectsCount`, `analysesCount`, `activeAnalysesCount`, счётчики замечаний последних анализов по `Critical/Error/Warning/Info`);
  - недавние проекты с метаданными (`analysesCount`, `latestAnalysisStatus`, `latestAnalysisAt`, `latestFindingsCount`, `disabledRulesCount`, `lastSyncedBranch`, `lastSyncedAt`);
  - последние анализы по доступным проектам.
- **`GET /api/analyses` (JWT, `GlobalAnalysesController`):** пагинированный список анализов по всем доступным проектам с фильтрами (`projectId`, `status`, `all`, `page`, `pageSize`) и метаданными (`projectId`, `projectName`, `commitHash`, `commitMessage`, `findingsCount`, `criticalCount`).
- **Контракты и тесты:** unit/integration-тесты в `Backend.Tests`, обновление `swagger.json` и `OpenApiContractIntegrationTests.cs`, перегенерация DTO в `clients/Cli` и `clients/Bot` (`Generate-ApiModels.ps1 -Check`).
- **Критерий приёмки:** `dotnet test CourseProject.slnx` и `NetScope.Bot.Tests` / `NetScope.Cli.Tests` зелёные; нулевой contract drift.

### Этап 1. Каркас Tauri v2, декомпозиция UI и настройка внешнего вида
- Инициализировать `clients/Desktop/src-tauri` (Tauri v2, `plugin-http`, `plugin-opener`, иконки, `tauri.conf.json`, npm-скрипты `tauri dev` / `tauri build`).
- Разбить монолитный `src/App.tsx` на модули без потери дизайна:
  - `src/types/` — модели API, ошибок и состояния;
  - `src/api/` — транспорт, `selectorPath.ts`, модули эндпоинтов;
  - `src/state/` — контексты аутентификации, темы/акцента/плотности и уведомлений (toast);
  - `src/components/` — `Topbar`, `NavTabs`, `FindingDrawer`, модалки, пагинация, бейджи;
  - `src/pages/` — `AuthPage`, `OverviewPage`, `ProjectsPage`, `ProjectDetailPage`, `AnalysesPage`, `RulesPage`, `AccountPage`, `UsersPage`, `SettingsPage`.
- Привести `Severity` к `Critical | Error | Warning | Info`.
- Реализовать выбор темы, акцентного цвета (6 пресетов + custom HEX) и плотности интерфейса с защитой от FOUC.
- **Критерий приёмки:** `npm run build` и `npm run tauri dev` запускают нативное окно без ошибок; переключение темы/акцента/плотности применяется мгновенно и сохраняется между перезапусками.

### Этап 2. HTTP-клиент, авторизация и настройки сервера
- Реализовать `apiClient`: подстановка `Authorization: Bearer`, разбор RFC 9457 `ProblemDetails` (`code`, `detail`, `errors`), обработка `429 Retry-After`, автоматический сброс сессии при `401`.
- Реализовать `TokenStorage` и хранение `ApiBaseUrl`.
- Реализовать `AuthPage` (вход, регистрация, индикатор доступности `GET /health`, быстрая смена URL API) и блок подключения к серверу в `SettingsPage`.
- **Критерий приёмки:** работают регистрация, вход, восстановление сессии при перезапуске, выход, проверка `/health` и понятное отображение ошибок валидации/авторизации.

### Этап 3. Главная, Проекты (CRUD) и Коммиты
- **Главная (`OverviewPage`):** подключение `GET /api/dashboard/overview` (сводные карточки, последние анализы, список недавних проектов, быстрые переходы).
- **Проекты (`ProjectsPage`, `ProjectDetailPage`):** список с пагинацией (`GET /api/projects`), переключатель «Все проекты» для `Admin`, создание (`POST`), редактирование (`PUT`), удаление с подтверждением (`DELETE`).
- **Коммиты (вкладка «Коммиты»):** пагинированный список (`GET .../commits`), синхронизация с GitHub (`POST .../github/sync` со сводкой `added`/`skipped`/`historyClassification`), ручная регистрация коммита по URL (`POST .../commits`).
- **Критерий приёмки:** полный жизненный цикл проектов и коммитов работает на реальном Backend.

### Этап 4. Анализы, фоновый опрос и замечания (`FindingDrawer`)
- **Общий раздел «Анализы» (`AnalysesPage`):** `GET /api/analyses` с фильтрами по проекту/статусу и пагинацией.
- **Вкладка «Анализы» в проекте:** `GET /api/projects/{id}/analyses`, запуск анализа последнего или выбранного коммита (`POST .../analyses` → `202 Accepted`), обработка `409 ANALYSIS_ALREADY_QUEUED`.
- **Live-опрос:** автоматический polling задач в статусе `Pending` / `Running` каждые 4–5 секунд с обновлением статусов и сводки по завершении.
- **Замечания:** серверная фильтрация по `Severity`, сортировка и пагинация через `QUERY /api/analyses/{id}/results`; в `FindingDrawer` — реальные `rule`, `analyzerType`, `filePath:lineNumber`, `message`, `recommendation`, кнопки «Открыть на GitHub» и «Копировать путь».
- **Критерий приёмки:** сквозной сценарий «запуск анализа → live-статус → фильтрация замечаний → переход в GitHub» работает без перезагрузки страницы.

### Этап 5. Правила проекта
- **Вкладка «Правила» в проекте:** `GET /api/projects/{id}/rules` и `PUT /api/projects/{id}/rules/{ruleId}` с безопасным переключением (откат и уведомление при ошибке).
- **Общий раздел «Правила» (`RulesPage`):** сводка отключённых правил по проектам, модалка настройки правил выбранного проекта, просмотр описания правила.
- **Критерий приёмки:** все 14 правил управляются на уровне проектов и сохраняются в PostgreSQL.

### Этап 6. Аккаунт (Профиль, GitHub PAT, Telegram-бот) и Администрирование
- **Аккаунт (`AccountPage`):**
  - смена `username` (`PUT /api/auth/me/username`) и пароля (`PUT /api/auth/me/password`) с немедленным обновлением сохранённого JWT;
  - карточка GitHub PAT (`GET/PUT/DELETE /api/auth/me/github`, скрытый ввод, памятка по Read-only правам);
  - карточка Telegram-бота: генерация одноразового токена и `deepLink` (`POST /api/auth/me/bot/link-token`) с копированием и открытием ссылки, статус (`GET /api/auth/me/bot`), тумблер уведомлений (`PUT /api/auth/me/bot/notifications`), отвязка с подтверждением (`DELETE /api/auth/me/bot`).
- **Пользователи (`UsersPage`, только для `Admin`):** список с пагинацией (`GET /api/admin/users`), смена имени (`PUT`), смена роли (`PUT .../role`), удаление с подтверждением (`DELETE`) и понятным отображением ограничений (`403`, `409 LAST_ADMIN_PROTECTED`, `USER_HAS_PROJECTS`).
- **Критерий приёмки:** полный функциональный паритет Desktop с CLI.

### Этап 7. Тесты, сборка релиза и документация
- Настроить Vitest в `clients/Desktop` и покрыть тестами `selectorPath`, парсер `ProblemDetails`, `apiClient`, логику акцентных цветов/контраста и ключевые экраны с моками API.
- Проверить `npm run build`, `npm test` и `npm run tauri build` (сборка нативного приложения под Windows).
- Актуализировать `README.md`, `clients/Desktop/README.md`, `docs/Технический регламент.md` и `docs/Исполнительное резюме.md`.

---

## 6. Чек-лист безопасности и качества
- JWT, пароли и GitHub PAT никогда не логируются и не передаются в URL/query-параметрах.
- Все ошибки API отображаются безопасно (без утечки стектрейсов и секретов).
- Все опасные операции (удаление проекта, пользователя, отвязка Telegram-бота, отключение GitHub) требуют подтверждения.
- В каждом этапе перед коммитом выполняются профильные сборки и тесты (`dotnet test`, `npm run build`, `npm test`).