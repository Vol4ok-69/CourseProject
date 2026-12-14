import { beforeEach, describe, expect, it } from "vitest";
import type { AnalysisResultDto } from "../types/api";
import {
  BUILT_IN_PROMPT_PRESETS,
  buildFixPrompt,
  createDefaultGuardrails,
  createDefaultPromptConfig,
  estimatePromptTokens,
  loadCustomPromptPresets,
  saveCustomPromptPresets,
  type PromptPreset
} from "./promptBuilder";

const sampleFindings: AnalysisResultDto[] = [
  {
    id: 1,
    rule: "CSHARP010",
    diagnosticCode: "CS0168",
    analyzerType: "CSharp",
    severity: "Error",
    filePath: "src/Backend/Application/Services/ProjectService.cs",
    lineNumber: 84,
    columnNumber: 19,
    message: "Переменная ex объявлена, но ни разу не использована.",
    recommendation: "Удалите неиспользуемую переменную или залогируйте исключение."
  },
  {
    id: 2,
    rule: "SEC001",
    diagnosticCode: null,
    analyzerType: "Security",
    severity: "Critical",
    filePath: "src/Backend/Api/AuthHelper.cs",
    lineNumber: 12,
    columnNumber: 9,
    message: "Обнаружен захардкоженный секрет.",
    recommendation: "Вынесите секрет в переменные окружения."
  },
  {
    id: 3,
    rule: "SQL001",
    diagnosticCode: null,
    analyzerType: "Sql",
    severity: "Warning",
    filePath: "src/Backend/Infrastructure/UserRepository.cs",
    lineNumber: 45,
    columnNumber: null,
    message: "Небезопасная конкатенация SQL.",
    recommendation: null
  }
];

const context = {
  analysisId: 24,
  projectName: "NetScope",
  commitHash: "4fc2c49abcdef"
};

describe("promptBuilder", () => {
  beforeEach(() => {
    window.localStorage.clear();
  });

  it("builds structured RU and EN prompts with metadata and constraints", () => {
    const ruPrompt = buildFixPrompt(sampleFindings, createDefaultPromptConfig({ language: "ru" }), context);
    expect(ruPrompt).toContain("**NetScope**");
    expect(ruPrompt).toContain("коммит `4fc2c49`, анализ #24");
    expect(ruPrompt).toContain("## Жёсткие ограничения");
    expect(ruPrompt).toContain("## Замечания к исправлению");
    expect(ruPrompt).toContain("## Критерии готовности (Definition of Done)");
    expect(ruPrompt).toContain("`CSHARP010` (`CS0168`) — строка 84, столбец 19");

    const enPrompt = buildFixPrompt(sampleFindings, createDefaultPromptConfig({ language: "en" }), context);
    expect(enPrompt).toContain("Fix the selected NetScope static analysis findings");
    expect(enPrompt).toContain("## Hard Constraints");
    expect(enPrompt).toContain("## Findings to Address");
    expect(enPrompt).toContain("## Definition of Done");
    expect(enPrompt).toContain("`CSHARP010` (`CS0168`) — line 84, col 19");
  });

  it("dynamically omits unchecked git constraints and entire Git item when all disabled", () => {
    const withoutCommit = buildFixPrompt(
      sampleFindings,
      createDefaultPromptConfig({
        guardrails: createDefaultGuardrails({ noGitCommit: false })
      }),
      context
    );
    expect(withoutCommit).not.toContain("git commit");
    expect(withoutCommit).toContain("git push");

    const withoutAnyGit = buildFixPrompt(
      sampleFindings,
      createDefaultPromptConfig({
        guardrails: createDefaultGuardrails({
          noGitCommit: false,
          noGitPush: false,
          noGitDestructive: false
        })
      }),
      context
    );
    expect(withoutAnyGit).not.toContain("**Git:**");
    expect(withoutAnyGit).not.toContain("git commit");
  });

  it("supports grouping modes (byFile, bySeverity, byRule) and toggles", () => {
    const bySeverity = buildFixPrompt(
      sampleFindings,
      createDefaultPromptConfig({
        grouping: "bySeverity",
        includeRecommendations: false,
        includeDiagnosticCodes: false,
        guardrails: createDefaultGuardrails({ allowSkipFalsePositives: false })
      }),
      context
    );
    expect(bySeverity).toContain("### Critical (1)");
    expect(bySeverity).toContain("### Error (1)");
    expect(bySeverity).toContain("### Warning (1)");
    expect(bySeverity).not.toContain("### Info");
    expect(bySeverity).not.toContain("CS0168");
    expect(bySeverity).not.toContain("Рекомендация:");
    expect(bySeverity).not.toContain("**Ложные срабатывания:**");

    const byRule = buildFixPrompt(
      sampleFindings,
      createDefaultPromptConfig({ grouping: "byRule" }),
      context
    );
    expect(byRule).toContain("### `SEC001` (Security · 1)");
    expect(byRule).toContain("### `CSHARP010` (CSharp · 1)");
  });

  it("supports fix, planFirst, and auditOnly modes", () => {
    const planPrompt = buildFixPrompt(
      sampleFindings,
      createDefaultPromptConfig({ mode: "planFirst" }),
      context
    );
    expect(planPrompt).toContain("составь план исправлений без редактирования кода");
    expect(planPrompt).toContain("Не изменяй код в репозитории до явного подтверждения плана");

    const auditPrompt = buildFixPrompt(
      sampleFindings,
      createDefaultPromptConfig({ mode: "auditOnly" }),
      context
    );
    expect(auditPrompt).toContain("Проведи аудит");
    expect(auditPrompt).toContain("Классифицируй каждое замечание");
    expect(auditPrompt).not.toContain("**Границы изменений:**");
    expect(auditPrompt).not.toContain("**Качество правок:**");

    const auditEnPrompt = buildFixPrompt(
      sampleFindings,
      createDefaultPromptConfig({ mode: "auditOnly", language: "en" }),
      context
    );
    expect(auditEnPrompt).not.toContain("**Change Scope:**");
    expect(auditEnPrompt).not.toContain("**Edit Quality:**");
  });

  it("configures clean-refactoring preset distinctly from safe-fix", () => {
    const safeFix = BUILT_IN_PROMPT_PRESETS.find((p) => p.id === "safe-fix");
    const cleanRef = BUILT_IN_PROMPT_PRESETS.find((p) => p.id === "clean-refactoring");
    expect(safeFix).toBeDefined();
    expect(cleanRef).toBeDefined();
    expect(cleanRef?.filterAnalyzers).toEqual(["CSharp", "Sql", "Database"]);
    expect(cleanRef?.config.guardrails.minimalDiff).toBe(false);
    expect(safeFix?.config.guardrails.minimalDiff).toBe(true);
    expect(cleanRef?.config.extraInstructions).toContain("1:1");
  });

  it("estimates tokens and persists custom presets in localStorage", () => {
    expect(estimatePromptTokens("")).toBe(0);
    expect(estimatePromptTokens("abcdefg")).toBe(2);

    const custom: PromptPreset = {
      id: "custom-1",
      name: "Мой пресет",
      description: "Тест",
      isBuiltIn: false,
      config: cloneConfigForTest()
    };

    saveCustomPromptPresets([custom]);
    const loaded = loadCustomPromptPresets();
    expect(loaded).toHaveLength(1);
    expect(loaded[0]?.name).toBe("Мой пресет");
    expect(loaded[0]?.isBuiltIn).toBe(false);
    expect(loaded[0]?.config.mode).toBe("planFirst");
  });
});

function cloneConfigForTest() {
  return {
    ...BUILT_IN_PROMPT_PRESETS[2]!.config,
    guardrails: { ...BUILT_IN_PROMPT_PRESETS[2]!.config.guardrails }
  };
}
