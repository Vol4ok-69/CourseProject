import { describe, expect, it } from "vitest";
import type { AnalysisResultDto } from "../types/api";
import { buildExportFilename } from "./fileExport";
import {
  buildFindingsExportPayload,
  extractRuleStats,
  filterFindingsForExport,
  serializeFindingsExport,
  type FindingsExportOptions
} from "./findingsExport";

const sampleFindings: AnalysisResultDto[] = [
  {
    id: 1,
    filePath: "src\\Services\\AuthService.cs",
    lineNumber: 42,
    columnNumber: 5,
    diagnosticCode: null,
    rule: "SEC001",
    message: "Hardcoded secret",
    severity: "Critical",
    recommendation: "Use secrets manager",
    analyzerType: "Security"
  },
  {
    id: 2,
    filePath: "src/Controllers/UsersController.cs",
    lineNumber: 15,
    columnNumber: 12,
    diagnosticCode: "CS0168",
    rule: "CSHARP010",
    message: "Unused variable",
    severity: "Warning",
    recommendation: "Remove variable",
    analyzerType: "CSharp"
  },
  {
    id: 3,
    filePath: "tests/UsersTests.cs",
    lineNumber: 8,
    columnNumber: null,
    diagnosticCode: null,
    rule: "CSHARP001",
    message: "Large class",
    severity: "Warning",
    recommendation: "Split class",
    analyzerType: "CSharp"
  },
  {
    id: 4,
    filePath: "src/Data/AppDbContext.cs",
    lineNumber: 90,
    columnNumber: null,
    diagnosticCode: null,
    rule: "DB06",
    message: "Unbounded string",
    severity: "Info",
    recommendation: "Set MaxLength",
    analyzerType: "Database"
  }
];

function createAllOptions(overrides?: Partial<FindingsExportOptions>): FindingsExportOptions {
  return {
    selectedRules: new Set(["SEC001", "CSHARP010", "CSHARP001", "DB06"]),
    selectedSeverities: new Set(["Critical", "Error", "Warning", "Info"]),
    selectedAnalyzers: new Set(["CSharp", "Security", "Sql", "Database"]),
    excludedPathPatterns: [],
    grouping: "flat",
    includeMetadata: true,
    prettyPrint: true,
    ...overrides
  };
}

describe("findingsExport", () => {
  it("extracts and sorts rule stats by max severity then code", () => {
    const stats = extractRuleStats(sampleFindings);
    expect(stats.map((s) => s.rule)).toEqual(["SEC001", "CSHARP001", "CSHARP010", "DB06"]);
    expect(stats[0]).toEqual({
      rule: "SEC001",
      analyzerType: "Security",
      count: 1,
      maxSeverity: "Critical"
    });
  });

  it("filters by rules, severities, analyzers, and normalized excluded paths", () => {
    const filtered = filterFindingsForExport(
      sampleFindings,
      createAllOptions({
        selectedRules: new Set(["SEC001", "CSHARP010", "CSHARP001"]),
        selectedSeverities: new Set(["Critical", "Warning"]),
        selectedAnalyzers: new Set(["Security", "CSharp"]),
        excludedPathPatterns: ["tests\\"]
      })
    );

    expect(filtered.map((f) => f.id)).toEqual([1, 2]);
  });

  it("builds flat, byFile, and byRule payloads with and without metadata", () => {
    const context = {
      analysisId: 77,
      projectName: "NetScope",
      commitHash: "1234567890abcdef"
    };

    const flat = buildFindingsExportPayload(
      sampleFindings,
      createAllOptions({ grouping: "flat", includeMetadata: true }),
      context
    ) as { meta: { exportedFindings: number; summary: Record<string, number> }; findings: unknown[] };

    expect(flat.meta.exportedFindings).toBe(4);
    expect(flat.meta.summary.Critical).toBe(1);
    expect(flat.findings).toHaveLength(4);

    const byFile = buildFindingsExportPayload(
      sampleFindings,
      createAllOptions({ grouping: "byFile", includeMetadata: false }),
      context
    ) as { meta?: unknown; files: Record<string, unknown[]> };

    expect(byFile.meta).toBeUndefined();
    expect(Object.keys(byFile.files)).toEqual([
      "src/Controllers/UsersController.cs",
      "src/Data/AppDbContext.cs",
      "src\\Services\\AuthService.cs",
      "tests/UsersTests.cs"
    ]);

    const byRuleJson = serializeFindingsExport(
      sampleFindings,
      createAllOptions({ grouping: "byRule", includeMetadata: true, prettyPrint: false }),
      context
    );
    const parsed = JSON.parse(byRuleJson) as { rules: Record<string, unknown[]> };
    expect(Object.keys(parsed.rules)).toEqual(["CSHARP001", "CSHARP010", "DB06", "SEC001"]);
  });

  it("builds safe export filenames", () => {
    expect(buildExportFilename("My Project / Core", "abcdef123456", 42, "json")).toBe(
      "netscope-my-project-core-abcdef1-analysis-42.json"
    );
    expect(buildExportFilename(undefined, undefined, 5, "md")).toBe(
      "netscope-project-head-analysis-5.md"
    );
  });
});
