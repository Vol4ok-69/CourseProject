import type { AnalysisResultDto, AnalyzerType, Severity } from "../types/api";

export type PromptMode = "fix" | "planFirst" | "auditOnly";
export type PromptGrouping = "byFile" | "bySeverity" | "byRule";
export type PromptFileScope = "strictFiles" | "filesAndTests" | "free";
export type PromptLanguage = "ru" | "en";

export interface PromptGuardrails {
  noGitCommit: boolean;
  noGitPush: boolean;
  noGitDestructive: boolean;
  minimalDiff: boolean;
  noSuppressWarnings: boolean;
  preservePublicApi: boolean;
  allowSkipFalsePositives: boolean;
  forbidMigrationsAndGenerated: boolean;
  runTests: boolean;
  testCommand: string;
  requireReport: boolean;
}

export interface PromptBuilderConfig {
  mode: PromptMode;
  fileScope: PromptFileScope;
  grouping: PromptGrouping;
  language: PromptLanguage;
  includeRecommendations: boolean;
  includeDiagnosticCodes: boolean;
  guardrails: PromptGuardrails;
  extraInstructions: string;
}

export interface PromptPreset {
  id: string;
  name: string;
  description: string;
  isBuiltIn: boolean;
  config: PromptBuilderConfig;
  filterSeverities?: Severity[];
  filterAnalyzers?: AnalyzerType[];
  filterRules?: string[];
}

export interface PromptMetadataContext {
  analysisId: number;
  projectName?: string;
  commitHash?: string;
}

export const CUSTOM_PRESETS_STORAGE_KEY = "netscope.promptBuilder.customPresets.v1";
export const EXTRA_INSTRUCTIONS_STORAGE_KEY = "netscope.promptBuilder.extraInstructions.v1";

const SEVERITY_ORDER: readonly Severity[] = ["Critical", "Error", "Warning", "Info"];
const SEVERITY_RANK: Record<Severity, number> = {
  Critical: 4,
  Error: 3,
  Warning: 2,
  Info: 1
};

export function createDefaultGuardrails(overrides?: Partial<PromptGuardrails>): PromptGuardrails {
  return {
    noGitCommit: true,
    noGitPush: true,
    noGitDestructive: true,
    minimalDiff: true,
    noSuppressWarnings: true,
    preservePublicApi: true,
    allowSkipFalsePositives: true,
    forbidMigrationsAndGenerated: true,
    runTests: true,
    testCommand: "dotnet test",
    requireReport: true,
    ...overrides
  };
}

export function createDefaultPromptConfig(overrides?: Partial<PromptBuilderConfig>): PromptBuilderConfig {
  return {
    mode: "fix",
    fileScope: "filesAndTests",
    grouping: "byFile",
    language: "ru",
    includeRecommendations: true,
    includeDiagnosticCodes: true,
    guardrails: createDefaultGuardrails(overrides?.guardrails),
    extraInstructions: "",
    ...overrides
  };
}

export const BUILT_IN_PROMPT_PRESETS: readonly PromptPreset[] = [
  {
    id: "safe-fix",
    name: "Безопасный фикс",
    description: "Исправление в выбранных файлах и тестах с защитой контрактов и миграций.",
    isBuiltIn: true,
    config: createDefaultPromptConfig()
  },
  {
    id: "hotfix-critical",
    name: "Hotfix (Critical + Error)",
    description: "Только Critical и Error, правки строго в затронутых файлах с минимальным diff.",
    isBuiltIn: true,
    filterSeverities: ["Critical", "Error"],
    config: createDefaultPromptConfig({
      mode: "fix",
      fileScope: "strictFiles",
      grouping: "byFile"
    })
  },
  {
    id: "plan-first",
    name: "План перед правками",
    description: "Сначала аудит контекста, отсев ложных срабатываний и план без редактирования кода.",
    isBuiltIn: true,
    config: createDefaultPromptConfig({
      mode: "planFirst",
      fileScope: "filesAndTests",
      grouping: "byFile"
    })
  },
  {
    id: "security-hardening",
    name: "Security Hardening",
    description: "Фокус на правилах Security, SQL001 и SQL003 без заглушек и с негативными тестами.",
    isBuiltIn: true,
    filterAnalyzers: ["Security"],
    filterRules: ["SQL001", "SQL003"],
    config: createDefaultPromptConfig({
      mode: "fix",
      fileScope: "filesAndTests",
      grouping: "byFile",
      extraInstructions:
        "Не используй захардкоженные значения/заглушки и добавь негативные тесты на исправленные уязвимости."
    })
  },
  {
    id: "clean-refactoring",
    name: "Чистый рефакторинг",
    description: "Улучшение структуры кода с сохранением публичных API, без миграций и с тестами.",
    isBuiltIn: true,
    filterAnalyzers: ["CSharp", "Sql", "Database"],
    config: createDefaultPromptConfig({
      mode: "fix",
      fileScope: "filesAndTests",
      grouping: "byFile",
      guardrails: createDefaultGuardrails({
        minimalDiff: false,
        preservePublicApi: true,
        forbidMigrationsAndGenerated: true,
        runTests: true
      }),
      extraInstructions:
        "Сохрани существующее поведение 1:1 без изменения бизнес-логики и публичных контрактов."
    })
  }
];

export function clonePromptConfig(config: PromptBuilderConfig): PromptBuilderConfig {
  return {
    ...config,
    guardrails: { ...config.guardrails }
  };
}

export function loadCustomPromptPresets(): PromptPreset[] {
  try {
    if (typeof window === "undefined" || !window.localStorage) {
      return [];
    }
    const raw = window.localStorage.getItem(CUSTOM_PRESETS_STORAGE_KEY);
    if (!raw) {
      return [];
    }
    const parsed = JSON.parse(raw);
    if (!Array.isArray(parsed)) {
      return [];
    }
    return parsed
      .filter((item): item is PromptPreset => {
        return (
          Boolean(item) &&
          typeof item.id === "string" &&
          typeof item.name === "string" &&
          Boolean(item.config) &&
          typeof item.config === "object"
        );
      })
      .map((item) => ({
        ...item,
        isBuiltIn: false,
        config: createDefaultPromptConfig({
          ...item.config,
          guardrails: createDefaultGuardrails(item.config.guardrails)
        })
      }));
  } catch {
    return [];
  }
}

export function saveCustomPromptPresets(presets: PromptPreset[]): void {
  try {
    if (typeof window === "undefined" || !window.localStorage) {
      return;
    }
    const sanitized = presets.map((p) => ({ ...p, isBuiltIn: false }));
    window.localStorage.setItem(CUSTOM_PRESETS_STORAGE_KEY, JSON.stringify(sanitized));
  } catch {
    // Игнорируем ошибки квоты/доступа localStorage
  }
}

export function loadSavedExtraInstructions(): string {
  try {
    if (typeof window === "undefined" || !window.localStorage) {
      return "";
    }
    return window.localStorage.getItem(EXTRA_INSTRUCTIONS_STORAGE_KEY) ?? "";
  } catch {
    return "";
  }
}

export function saveExtraInstructions(text: string): void {
  try {
    if (typeof window === "undefined" || !window.localStorage) {
      return;
    }
    if (text.trim().length === 0) {
      window.localStorage.removeItem(EXTRA_INSTRUCTIONS_STORAGE_KEY);
    } else {
      window.localStorage.setItem(EXTRA_INSTRUCTIONS_STORAGE_KEY, text);
    }
  } catch {
    // Игнорируем ошибки квоты/доступа localStorage
  }
}

export function estimatePromptTokens(text: string): number {
  if (!text) {
    return 0;
  }
  return Math.ceil(text.length / 3.5);
}

function formatShortCommit(commitHash?: string): string {
  const trimmed = commitHash?.trim();
  if (!trimmed) {
    return "";
  }
  return trimmed.slice(0, 7);
}

function buildHeader(config: PromptBuilderConfig, context: PromptMetadataContext): string {
  const project = context.projectName?.trim() || "NetScope";
  const shortCommit = formatShortCommit(context.commitHash);
  const commitPart =
    config.language === "ru"
      ? shortCommit
        ? `коммит \`${shortCommit}\`, `
        : ""
      : shortCommit
        ? `commit \`${shortCommit}\`, `
        : "";

  if (config.language === "ru") {
    switch (config.mode) {
      case "planFirst":
        return `Проанализируй выбранные замечания статического анализа NetScope в репозитории проекта **${project}** (${commitPart}анализ #${context.analysisId}) и составь план исправлений без редактирования кода.`;
      case "auditOnly":
        return `Проведи аудит выбранных замечаний статического анализа NetScope в репозитории проекта **${project}** (${commitPart}анализ #${context.analysisId}) без редактирования кода.`;
      case "fix":
      default:
        return `Исправь выбранные замечания статического анализа NetScope в репозитории проекта **${project}** (${commitPart}анализ #${context.analysisId}).`;
    }
  }

  switch (config.mode) {
    case "planFirst":
      return `Analyze the selected NetScope static analysis findings in the **${project}** repository (${commitPart}analysis #${context.analysisId}) and produce a fix plan without editing code yet.`;
    case "auditOnly":
      return `Audit the selected NetScope static analysis findings in the **${project}** repository (${commitPart}analysis #${context.analysisId}) without editing code.`;
    case "fix":
    default:
      return `Fix the selected NetScope static analysis findings in the **${project}** repository (${commitPart}analysis #${context.analysisId}).`;
  }
}

function joinNaturalList(items: string[], conj: string): string {
  if (items.length === 0) {
    return "";
  }
  if (items.length === 1) {
    return items[0];
  }
  return `${items.slice(0, -1).join(", ")} ${conj} ${items[items.length - 1]}`;
}

function buildConstraintsSection(config: PromptBuilderConfig): string {
  const { guardrails, fileScope, language, mode } = config;
  const items: string[] = [];

  if (language === "ru") {
    const gitProhibitions: string[] = [];
    if (guardrails.noGitCommit) {
      gitProhibitions.push("`git commit`");
    }
    if (guardrails.noGitPush) {
      gitProhibitions.push("`git push`");
    }
    if (guardrails.noGitDestructive) {
      gitProhibitions.push("`git stash`", "`git restore`", "`git reset`");
    }
    if (gitProhibitions.length > 0) {
      items.push(`**Git:** не выполняй ${joinNaturalList(gitProhibitions, "и")}.`);
    }

    if (mode !== "fix") {
      const modeRule =
        mode === "planFirst"
          ? "**Режим без правок:** на этом шаге не редактируй файлы в рабочем дереве — сначала представь план и дождись явного подтверждения."
          : "**Режим аудита:** не редактируй файлы в рабочем дереве — выполни только проверку контекста и классификацию замечаний.";
      items.push(modeRule);
    }

    if (mode !== "auditOnly") {
      const scopeParts: string[] = [];
      if (fileScope === "strictFiles") {
        scopeParts.push("изменяй только перечисленные ниже файлы.");
      } else if (fileScope === "filesAndTests") {
        scopeParts.push("изменяй только перечисленные ниже файлы и соответствующие им тесты.");
      } else {
        scopeParts.push("при необходимости можешь затрагивать смежные файлы проекта в рамках задачи.");
      }
      if (guardrails.forbidMigrationsAndGenerated) {
        scopeParts.push("Не изменяй миграции EF Core (`Migrations/`) и автогенерируемые файлы (`*.g.cs`, `*.g.ts`).");
      }
      items.push(`**Границы изменений:** ${scopeParts.join(" ")}`);

      const qualityParts: string[] = [];
      if (guardrails.minimalDiff) {
        qualityParts.push("вноси минимальный diff — не рефактори несвязанный код.");
      }
      if (guardrails.noSuppressWarnings) {
        qualityParts.push("Не подавляй предупреждения через `#pragma warning disable` или `[SuppressMessage]`.");
      }
      if (guardrails.preservePublicApi) {
        qualityParts.push("Сохрани обратную совместимость публичных API и сигнатур.");
      }
      if (qualityParts.length > 0) {
        items.push(`**Качество правок:** ${qualityParts.join(" ")}`);
      }
    }

    if (guardrails.allowSkipFalsePositives) {
      items.push(
        "**Ложные срабатывания:** перед правкой проверь контекст файла. Если замечание является ложным срабатыванием или его исправление ломает контракт/логику — **не меняй этот участок**, а перечисли его в итоговом отчёте с кратким обоснованием."
      );
    }

    const numbered = items.map((item, idx) => `${idx + 1}. ${item}`).join("\n");
    return `## Жёсткие ограничения\n${numbered}`;
  }

  const gitProhibitions: string[] = [];
  if (guardrails.noGitCommit) {
    gitProhibitions.push("`git commit`");
  }
  if (guardrails.noGitPush) {
    gitProhibitions.push("`git push`");
  }
  if (guardrails.noGitDestructive) {
    gitProhibitions.push("`git stash`", "`git restore`", "`git reset`");
  }
  if (gitProhibitions.length > 0) {
    items.push(`**Git:** do not run ${joinNaturalList(gitProhibitions, "or")}.`);
  }

  if (mode !== "fix") {
    const modeRule =
      mode === "planFirst"
        ? "**Read-only planning:** do not edit any files in the working tree yet — present your plan first and wait for explicit confirmation."
        : "**Audit-only mode:** do not edit any files in the working tree — only verify context and classify the findings.";
    items.push(modeRule);
  }

  if (mode !== "auditOnly") {
    const scopeParts: string[] = [];
    if (fileScope === "strictFiles") {
      scopeParts.push("modify only the files listed below.");
    } else if (fileScope === "filesAndTests") {
      scopeParts.push("modify only the files listed below and their corresponding tests.");
    } else {
      scopeParts.push("you may touch related project files as needed within the scope of these fixes.");
    }
    if (guardrails.forbidMigrationsAndGenerated) {
      scopeParts.push("Do not modify EF Core migrations (`Migrations/`) or auto-generated files (`*.g.cs`, `*.g.ts`).");
    }
    items.push(`**Change Scope:** ${scopeParts.join(" ")}`);

    const qualityParts: string[] = [];
    if (guardrails.minimalDiff) {
      qualityParts.push("keep a minimal diff — do not refactor unrelated code.");
    }
    if (guardrails.noSuppressWarnings) {
      qualityParts.push("Do not suppress warnings using `#pragma warning disable` or `[SuppressMessage]`.");
    }
    if (guardrails.preservePublicApi) {
      qualityParts.push("Preserve backward compatibility of public APIs and signatures.");
    }
    if (qualityParts.length > 0) {
      items.push(`**Edit Quality:** ${qualityParts.join(" ")}`);
    }
  }

  if (guardrails.allowSkipFalsePositives) {
    items.push(
      "**False Positives:** inspect the surrounding file context before editing. If a finding is a false positive or fixing it would break a contract or intended logic, **leave that code untouched** and list it in the final report with a brief justification."
    );
  }

  const numbered = items.map((item, idx) => `${idx + 1}. ${item}`).join("\n");
  return `## Hard Constraints\n${numbered}`;
}

function formatLocationSuffix(
  finding: AnalysisResultDto,
  language: PromptLanguage,
  includeLine: boolean
): string {
  const hasCol = typeof finding.columnNumber === "number" && finding.columnNumber > 0;
  if (language === "ru") {
    if (!includeLine) {
      return hasCol ? `, столбец ${finding.columnNumber}` : "";
    }
    return hasCol
      ? `строка ${finding.lineNumber}, столбец ${finding.columnNumber}`
      : `строка ${finding.lineNumber}`;
  }
  if (!includeLine) {
    return hasCol ? `, col ${finding.columnNumber}` : "";
  }
  return hasCol ? `line ${finding.lineNumber}, col ${finding.columnNumber}` : `line ${finding.lineNumber}`;
}

function formatDiagnosticPart(finding: AnalysisResultDto, includeDiagnosticCodes: boolean): string {
  if (!includeDiagnosticCodes || !finding.diagnosticCode) {
    return "";
  }
  return ` (\`${finding.diagnosticCode}\`)`;
}

function sortFindingsStable(findings: AnalysisResultDto[]): AnalysisResultDto[] {
  return [...findings].sort((a, b) => {
    const fileCmp = (a.filePath ?? "").localeCompare(b.filePath ?? "");
    if (fileCmp !== 0) {
      return fileCmp;
    }
    if (a.lineNumber !== b.lineNumber) {
      return a.lineNumber - b.lineNumber;
    }
    const colA = a.columnNumber ?? 0;
    const colB = b.columnNumber ?? 0;
    if (colA !== colB) {
      return colA - colB;
    }
    return SEVERITY_RANK[b.severity] - SEVERITY_RANK[a.severity];
  });
}

function formatIssueAndRec(
  finding: AnalysisResultDto,
  language: PromptLanguage,
  includeRecommendations: boolean
): string[] {
  const lines: string[] = [];
  const issueLabel = language === "ru" ? "Проблема" : "Issue";
  const recLabel = language === "ru" ? "Рекомендация" : "Recommendation";
  lines.push(`  - ${issueLabel}: ${finding.message}`);
  if (includeRecommendations && finding.recommendation && finding.recommendation.trim().length > 0) {
    lines.push(`  - ${recLabel}: ${finding.recommendation.trim()}`);
  }
  return lines;
}

function buildFindingsSection(findings: AnalysisResultDto[], config: PromptBuilderConfig): string {
  const { grouping, language, includeRecommendations, includeDiagnosticCodes } = config;
  const sorted = sortFindingsStable(findings);

  const groupingTitle =
    language === "ru"
      ? grouping === "byFile"
        ? "## Замечания к исправлению (сгруппированы по файлам)"
        : grouping === "bySeverity"
          ? "## Замечания к исправлению (сгруппированы по критичности)"
          : "## Замечания к исправлению (сгруппированы по правилам)"
      : grouping === "byFile"
        ? "## Findings to Address (grouped by file)"
        : grouping === "bySeverity"
          ? "## Findings to Address (grouped by severity)"
          : "## Findings to Address (grouped by rule)";

  if (sorted.length === 0) {
    const emptyMsg =
      language === "ru"
        ? "_Нет выбранных замечаний под текущие фильтры._"
        : "_No findings match the current selection._";
    return `${groupingTitle}\n\n${emptyMsg}`;
  }

  const blocks: string[] = [groupingTitle];

  if (grouping === "byFile") {
    const byFile = new Map<string, AnalysisResultDto[]>();
    for (const item of sorted) {
      const key = item.filePath || "(unknown)";
      const list = byFile.get(key) ?? [];
      list.push(item);
      byFile.set(key, list);
    }

    const fileKeys = Array.from(byFile.keys()).sort((a, b) => a.localeCompare(b));
    for (const filePath of fileKeys) {
      const items = byFile.get(filePath) ?? [];
      const itemLines: string[] = [`### \`${filePath}\``];
      for (const f of items) {
        const diag = formatDiagnosticPart(f, includeDiagnosticCodes);
        const loc = formatLocationSuffix(f, language, true);
        itemLines.push(`- **[${f.severity}] \`${f.rule}\`${diag} — ${loc}**`);
        itemLines.push(...formatIssueAndRec(f, language, includeRecommendations));
      }
      blocks.push(itemLines.join("\n"));
    }
  } else if (grouping === "bySeverity") {
    for (const severity of SEVERITY_ORDER) {
      const items = sorted.filter((f) => f.severity === severity);
      if (items.length === 0) {
        continue;
      }
      const itemLines: string[] = [`### ${severity} (${items.length})`];
      for (const f of items) {
        const diag = formatDiagnosticPart(f, includeDiagnosticCodes);
        const colSuffix = formatLocationSuffix(f, language, false);
        itemLines.push(
          `- **\`${f.rule}\`${diag} · \`${f.filePath}:${f.lineNumber}\`${colSuffix}**`
        );
        itemLines.push(...formatIssueAndRec(f, language, includeRecommendations));
      }
      blocks.push(itemLines.join("\n"));
    }
  } else {
    const byRule = new Map<string, AnalysisResultDto[]>();
    for (const item of sorted) {
      const list = byRule.get(item.rule) ?? [];
      list.push(item);
      byRule.set(item.rule, list);
    }
    const ruleKeys = Array.from(byRule.keys()).sort((a, b) => {
      const itemsA = byRule.get(a) ?? [];
      const itemsB = byRule.get(b) ?? [];
      const maxA = Math.max(...itemsA.map((x) => SEVERITY_RANK[x.severity]));
      const maxB = Math.max(...itemsB.map((x) => SEVERITY_RANK[x.severity]));
      if (maxB !== maxA) {
        return maxB - maxA;
      }
      return a.localeCompare(b);
    });

    for (const rule of ruleKeys) {
      const items = byRule.get(rule) ?? [];
      const analyzer = items[0]?.analyzerType ?? "CSharp";
      const itemLines: string[] = [`### \`${rule}\` (${analyzer} · ${items.length})`];
      for (const f of items) {
        const diag = formatDiagnosticPart(f, includeDiagnosticCodes);
        const colSuffix = formatLocationSuffix(f, language, false);
        itemLines.push(
          `- **[${f.severity}]${diag} \`${f.filePath}:${f.lineNumber}\`${colSuffix}**`
        );
        itemLines.push(...formatIssueAndRec(f, language, includeRecommendations));
      }
      blocks.push(itemLines.join("\n"));
    }
  }

  return blocks.join("\n\n");
}

function buildDefinitionOfDone(config: PromptBuilderConfig): string {
  const { mode, language, guardrails } = config;
  const items: string[] = [];

  if (language === "ru") {
    if (mode === "planFirst") {
      items.push(
        "Проверь контекст каждого указанного файла и отдели подтверждённые замечания от возможных ложных срабатываний."
      );
      items.push(
        "Представь пошаговый план исправлений (файлы, предлагаемые изменения и риски) и список возможных ложных срабатываний."
      );
      items.push("Не изменяй код в репозитории до явного подтверждения плана.");
    } else if (mode === "auditOnly") {
      items.push(
        "Классифицируй каждое замечание как подтверждённое или ложное срабатывание с кратким техническим обоснованием по коду."
      );
      items.push("Для подтверждённых замечаний предложи рекомендуемый способ исправления без редактирования файлов.");
    } else {
      items.push("Все подтверждённые замечания исправлены идиоматично, без ухудшения читаемости и производительности.");
      if (guardrails.runTests) {
        const cmd = guardrails.testCommand.trim() || "dotnet test";
        items.push(`После правок выполнена проверка: \`${cmd}\` — все тесты проходят.`);
      }
      if (guardrails.requireReport) {
        items.push(
          "В ответе приведи краткий отчёт: список изменённых файлов, что исправлено, какие замечания пропущены как ложные срабатывания (если есть) и результат запуска тестов."
        );
      }
    }
    const numbered = items.map((item, idx) => `${idx + 1}. ${item}`).join("\n");
    return `## Критерии готовности (Definition of Done)\n${numbered}`;
  }

  if (mode === "planFirst") {
    items.push(
      "Inspect the context of each listed file and separate confirmed findings from potential false positives."
    );
    items.push(
      "Present a step-by-step fix plan (target files, proposed edits, and risks) along with any potential false positives."
    );
    items.push("Do not modify any files in the repository until the plan is explicitly approved.");
  } else if (mode === "auditOnly") {
    items.push(
      "Classify each finding as either confirmed or a false positive with a concise code-backed explanation."
    );
    items.push("For confirmed findings, suggest the recommended fix without editing any files.");
  } else {
    items.push("All confirmed findings are fixed idiomatically without degrading readability or performance.");
    if (guardrails.runTests) {
      const cmd = guardrails.testCommand.trim() || "dotnet test";
      items.push(`After editing, run \`${cmd}\` and ensure all tests pass.`);
    }
    if (guardrails.requireReport) {
      items.push(
        "Provide a concise final report listing modified files, what was fixed, any findings skipped as false positives, and test results."
      );
    }
  }

  const numbered = items.map((item, idx) => `${idx + 1}. ${item}`).join("\n");
  return `## Definition of Done\n${numbered}`;
}

export function buildFixPrompt(
  findings: AnalysisResultDto[],
  config: PromptBuilderConfig,
  context: PromptMetadataContext
): string {
  const sections: string[] = [buildHeader(config, context), buildConstraintsSection(config)];

  const extra = config.extraInstructions.trim();
  if (extra.length > 0) {
    const extraHeading =
      config.language === "ru" ? "## Дополнительные инструкции" : "## Additional Instructions";
    sections.push(`${extraHeading}\n${extra}`);
  }

  sections.push(buildFindingsSection(findings, config));
  sections.push(buildDefinitionOfDone(config));

  return sections.join("\n\n");
}
