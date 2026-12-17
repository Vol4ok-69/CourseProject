# NetScope

Платформа статического анализа кода C# (`.NET 10`) и схем баз данных Entity Framework Core на уровне проектов и коммитов с хранением истории в PostgreSQL 17.

---

## 1. Назначение и архитектура

NetScope выполняет статический анализ репозиториев по **46 правилам** без запуска анализируемого кода:
- **C# (`src/Analyzers/CSharp`):** `CSHARP001`–`CSHARP013` (Roslyn AST).
- **EF Core / БД (`src/Analyzers/Database` + `src/Analyzers/Database.Runner`):** `DB01`–`DB08` (Roslyn AST + изолированный Docker-контейнер `netscope-database-analyzer:latest` с `--network none`, `--read-only`, `tmpfs`, non-root).
- **SQL в коде (`src/Analyzers/Sql`):** `SQL001`–`SQL006`.
- **Безопасность (`src/Analyzers/Security`):** `SEC001`–`SEC009`.

**Архитектура:**
- **Backend (`src/Backend/`):** модульный монолит на ASP.NET Core (`.NET 10`) со слоями `Domain`, `Application`, `Infrastructure`, `Api` (13 контроллеров, 61 OpenAPI-операция, JWT + `BotApiKey`, очередь задач и `BotNotificationOutbox` в PostgreSQL, логирование Serilog с ротацией `logs/netscope-*.log`).
- **Тонкие REST-клиенты (не обращаются к БД напрямую):**
  - **NetScope CLI (`clients/Cli`):** консольный клиент (`.NET 10` / `Spectre.Console`), 9 групп команд + `dashboard`.
  - **NetScope Desktop (`clients/Desktop`):** настольное приложение (`Tauri v2` + `React 18` + `TypeScript` + `Vite 6`).
  - **NetScope Bot (`clients/Bot`):** Telegram-бот (`.NET 10` / `Telegram.Bot`) с inline-навигацией и фоновой доставкой уведомлений из Outbox.

---

## 2. Установка (сервер и клиенты)

### Клонирование
```bash
git clone https://github.com/Vol4ok-69/CourseProject.git
cd CourseProject
```

### NetScope CLI (`2.0.0`)
- **Готовые self-contained сборки** (`win-x64`, `linux-x64`, `osx-arm64`) доступны в [GitHub Releases (`cli-v2.0.0`)](https://github.com/Vol4ok-69/CourseProject/releases/tag/cli-v2.0.0).
- **Установщики из репозитория:**
  - Windows (PowerShell): `.\installers\cli_installer.ps1` (удаление: `.\installers\cli_uninstaller.ps1`)
  - Linux / macOS: `./installers/cli_installer.sh` (удаление: `./installers/cli_uninstaller.sh`)

### NetScope Desktop (`2.0.0`)
- **Готовые пакеты** (`.exe` NSIS, `.msi`, `.AppImage`/`.deb`, `.app`/`.dmg`) доступны в [GitHub Releases (`desktop-v2.0.0`)](https://github.com/Vol4ok-69/CourseProject/releases/tag/desktop-v2.0.0).
- **Установка на Windows:**
  ```powershell
  .\installers\desktop_installer.ps1 -ArtifactPath .\NetScope.Desktop_2.0.0_x64-setup.exe
  # удаление: .\installers\desktop_uninstaller.ps1
  ```

---

## 3. Конфигурация (`.env` / `Options`) и запуск сервера

Скопируйте шаблон конфигурации и задайте секреты:
```bash
cp .env.example .env
```

> [!WARNING]
> Никогда не коммитьте `.env` в Git и не передавайте секреты в логи или командную строку.

**Основные параметры `.env` и секции `appsettings.json`:**
- **БД и хранилище:** строка подключения PostgreSQL (`POSTGRES_*` / `ConnectionStrings:DefaultConnection`), `Storage:AnalysisPath`.
- **Аутентификация и шифрование:** `JWT_KEY`, `JWT_ISSUER`, `JWT_AUDIENCE`, `TOKEN_ENCRYPTION_KEY`.
- **Telegram-бот:** `BOT_API_KEY`, `TELEGRAM_BOT_TOKEN`, `BOT_USERNAME`.
- **Валидируемые `Options`-секции:** `AnalysisQueue`, `RepositorySource`, `DatabaseAnalyzer`, `RateLimiting`, `Bot`, `BotClient`.

**Запуск через Docker Compose:**
```bash
# Базовый стек (postgres + database-analyzer-build + backend)
docker compose up -d --build

# Стек вместе с Telegram-ботом
docker compose --profile bot up -d --build
```

- **API:** `http://localhost:5000` (проверка: `GET http://localhost:5000/health`, Swagger UI: `/swagger` при включённом Swagger).
- **PostgreSQL 17:** `localhost:5433`.

---

## 4. Запуск и использование клиентов

### NetScope CLI (`netscope`)
Токен JWT сохраняется в системном хранилище ОС (`ktsu.CredentialCache`). Поддерживаются форматы вывода `table` и `json`.
```bash
netscope system health
netscope auth login <USERNAME> --password-stdin
netscope dashboard
netscope projects list
netscope analyses run <PROJECT>
netscope analyses export <ANALYSIS_ID> --out report.json
netscope bot link
```

### NetScope Desktop
Запуск из исходников (требуются Node.js LTS и Rust):
```bash
cd clients/Desktop
npm ci
npm run tauri:dev      # режим разработки
npm run tauri:build    # релизная сборка
```
В настройках приложения задаётся `API Base URL` (по умолчанию `http://localhost:5000`). Доступны: вход/регистрация, управление проектами и синхронизация с GitHub, запуск и удаление анализов, фильтрация замечаний (`QUERY`), настройка всех 46 правил, экспорт JSON, конструктор промптов (`PromptBuilder`), привязка GitHub PAT / Telegram-бота и панель администратора.

### Telegram-бот (`clients/Bot`)
1. Получите одноразовый токен через `netscope bot link` (или в разделе «Аккаунт» Desktop).
2. Отправьте боту `/start <token>` (отвязка: `/unlink`).
3. Используйте inline-меню и команды: `/menu`, `/projects`, `/analyses`, `/status`. Бот доставляет уведомления о завершении анализов из `BotNotificationOutbox` и поддерживает экспорт отчётов (`.md` / `.json`).

---

## Лицензия

`NetScope` распространяется под лицензией **GNU General Public License v3.0** ([LICENSE](LICENSE)).  
Copyright (C) 2026 Kizim Ivan (Кизим Иван).
