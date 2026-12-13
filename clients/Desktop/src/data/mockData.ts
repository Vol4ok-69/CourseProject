import type { DemoAnalysisItem, DemoFinding, DemoProject, DemoRuleItem, DemoUserItem } from "../types/ui";

export const initialProjects: DemoProject[] = [
  { id: 1, name: "CourseProject", repo: "ivankizim/CourseProject", language: "C#", updated: "12 минут назад", analyses: 18, findings: 24, status: "Completed", branch: "main", description: "Курсовой проект – система анализа структуры и качества программного кода.", visibility: "Private" },
  { id: 2, name: "DatabaseAnalyzer", repo: "ivankizim/DatabaseAnalyzer", language: "C#", updated: "Вчера", analyses: 12, findings: 8, status: "Completed", branch: "develop", description: "Инструменты анализа схем баз данных и проверки структурных правил.", visibility: "Private" },
  { id: 3, name: "NetScope", repo: "ivankizim/NetScope", language: "C# · TypeScript", updated: "5 декабря", analyses: 9, findings: 0, status: "Running", branch: "main", description: "Платформа статического анализа проектов и агрегирования результатов.", visibility: "Private" },
  { id: 4, name: "DesktopClient", repo: "ivankizim/DesktopClient", language: "TypeScript", updated: "4 декабря", analyses: 3, findings: 11, status: "Failed", branch: "feature/ui", description: "Клиентское приложение для работы с NetScope API.", visibility: "Private" }
];

export const initialFindings: DemoFinding[] = [
  { id: "RSL-1042", project: "CourseProject", analysisId: 284, rule: "SEC003", title: "Использование небезопасного TLS", severity: "Critical", analyzer: "Security", file: "src/Infrastructure/HttpClientFactory.cs", line: 84, description: "Обнаружена конфигурация, отключающая проверку сертификата сервера. Это может привести к атаке посредника." },
  { id: "RSL-1039", project: "CourseProject", analysisId: 284, rule: "DB04", title: "Отсутствует индекс внешнего ключа", severity: "Error", analyzer: "Database", file: "src/Infrastructure/Configurations/OrderConfiguration.cs", line: 32, description: "Внешний ключ используется в связях, но индекс для соответствующего столбца не обнаружен." },
  { id: "RSL-1036", project: "CourseProject", analysisId: 284, rule: "CSHARP002", title: "Слишком длинный метод", severity: "Warning", analyzer: "CSharp", file: "src/Application/Services/ProjectService.cs", line: 118, description: "Метод превышает установленный порог сложности и размера. Рассмотрите разделение ответственности." },
  { id: "RSL-1028", project: "DatabaseAnalyzer", analysisId: 282, rule: "SQL002", title: "Потенциально неэффективный запрос", severity: "Info", analyzer: "Sql", file: "src/Infrastructure/Repositories/ProjectRepository.cs", line: 67, description: "Обнаружена конструкция запроса, которая может приводить к избыточной загрузке данных." },
  { id: "RSL-1021", project: "DesktopClient", analysisId: 281, rule: "SEC001", title: "Возможное хранение секрета", severity: "Error", analyzer: "Security", file: "src/Api/appsettings.Development.json", line: 14, description: "В конфигурации обнаружена строка, похожая на секрет. Проверьте источник значения и способ хранения." }
];

export const initialAnalyses: DemoAnalysisItem[] = [
  { id: 284, project: "CourseProject", commit: "a7e163d", message: "feat(cli): add admin commands", date: "08.12.2026, 12:41", status: "Completed", findings: 24, duration: "2 мин 18 сек" },
  { id: 283, project: "NetScope", commit: "b83c21a", message: "fix(api): stabilize query filters", date: "07.12.2026, 18:06", status: "Running", findings: 0, duration: "Выполняется" },
  { id: 282, project: "DatabaseAnalyzer", commit: "9f1d8a2", message: "refactor: isolate metadata reader", date: "07.12.2026, 15:22", status: "Completed", findings: 8, duration: "1 мин 46 сек" },
  { id: 281, project: "DesktopClient", commit: "e21ac04", message: "feat: initial desktop shell", date: "06.12.2026, 11:06", status: "Failed", findings: 11, duration: "43 сек" }
];

export const rulesCatalog: DemoRuleItem[] = [
  { id: "CSHARP001", name: "Большой класс", analyzer: "CSharp", severity: "Warning" },
  { id: "CSHARP002", name: "Длинный метод", analyzer: "CSharp", severity: "Warning" },
  { id: "DB01", name: "Нарушение нормализации", analyzer: "Database", severity: "Error" },
  { id: "DB04", name: "Отсутствует индекс внешнего ключа", analyzer: "Database", severity: "Error" },
  { id: "SQL001", name: "Проблемная конструкция SQL", analyzer: "Sql", severity: "Warning" },
  { id: "SEC003", name: "Небезопасный TLS", analyzer: "Security", severity: "Critical" }
];

export const initialDisabledRulesByProject: Record<number, string[]> = {
  1: ["CSHARP002", "DB04"],
  2: ["SQL001"],
  3: ["SEC003"]
};

export const initialUsers: DemoUserItem[] = [
  { name: "Ivan Kizim", login: "ivankizim", role: "Admin" },
  { name: "Developer", login: "developer", role: "User" },
  { name: "Test Account", login: "test-user", role: "User" }
];
