import type { AnalysisResultDto, AnalyzerType, Severity } from "../types/api";

export type ExportGrouping = "flat" | "byFile" | "byRule";

export interface ExportMetadataContext {
  analysisId: number;
  projectName?: string;
  commitHash?: string;
  status?: string;
  createdAt?: string;
  completedAt?: string | null;
}

export interface FindingsExportOptions {
  selectedRules: ReadonlySet<string>;
  selectedSeverities: ReadonlySet<Severity>;
  selectedAnalyzers: ReadonlySet<AnalyzerType>;
  excludedPathPatterns: string[];
  grouping: ExportGrouping;
  includeMetadata: boolean;
  prettyPrint: boolean;
}

export interface RuleStat {
  rule: string;
  analyzerType: AnalyzerType;
  count: number;
  maxSeverity: Severity;
}

export interface ExportedFinding {
  id: number;
  rule: string;
  diagnosticCode: string | null;
  analyzerType: AnalyzerType;
  severity: Severity;
  filePath: string;
  lineNumber: number;
  columnNumber: number | null;
  message: string;
  recommendation: string | null;
}

const SEVERITY_RANK: Record<Severity, number> = {
  Critical: 4,
  Error: 3,
  Warning: 2,
  Info: 1
};

function normalizePath(path: string): string {
  return path.replace(/\\/g, "/").toLowerCase();
}

export function extractRuleStats(findings: AnalysisResultDto[]): RuleStat[] {
  const map = new Map<string, RuleStat>();

  for (const item of findings) {
    const existing = map.get(item.rule);
    if (!existing) {
      map.set(item.rule, {
        rule: item.rule,
        analyzerType: item.analyzerType,
        count: 1,
        maxSeverity: item.severity
      });
      continue;
    }

    existing.count += 1;
    if (SEVERITY_RANK[item.severity] > SEVERITY_RANK[existing.maxSeverity]) {
      existing.maxSeverity = item.severity;
    }
  }

  return Array.from(map.values()).sort((a, b) => {
    const rankDiff = SEVERITY_RANK[b.maxSeverity] - SEVERITY_RANK[a.maxSeverity];
    if (rankDiff !== 0) {
      return rankDiff;
    }
    return a.rule.localeCompare(b.rule);
  });
}

export function filterFindingsForExport(
  findings: AnalysisResultDto[],
  options: FindingsExportOptions
): AnalysisResultDto[] {
  const normalizedExcludes = options.excludedPathPatterns
    .map((p) => normalizePath(p.trim()))
    .filter((p) => p.length > 0);

  return findings.filter((item) => {
    if (!options.selectedRules.has(item.rule)) {
      return false;
    }
    if (!options.selectedSeverities.has(item.severity)) {
      return false;
    }
    if (!options.selectedAnalyzers.has(item.analyzerType)) {
      return false;
    }

    if (normalizedExcludes.length > 0) {
      const normalizedFile = normalizePath(item.filePath ?? "");
      for (const pattern of normalizedExcludes) {
        if (normalizedFile.includes(pattern)) {
          return false;
        }
      }
    }

    return true;
  });
}

function toExportedFinding(item: AnalysisResultDto): ExportedFinding {
  return {
    id: item.id,
    rule: item.rule,
    diagnosticCode: item.diagnosticCode ?? null,
    analyzerType: item.analyzerType,
    severity: item.severity,
    filePath: item.filePath,
    lineNumber: item.lineNumber,
    columnNumber: item.columnNumber ?? null,
    message: item.message,
    recommendation: item.recommendation ?? null
  };
}

export function buildFindingsExportPayload(
  findings: AnalysisResultDto[],
  options: FindingsExportOptions,
  context: ExportMetadataContext
): unknown {
  const filtered = filterFindingsForExport(findings, options);
  const exported = filtered.map(toExportedFinding);

  const summary: Record<Severity, number> = {
    Critical: 0,
    Error: 0,
    Warning: 0,
    Info: 0
  };
  for (const item of exported) {
    summary[item.severity] += 1;
  }

  const meta = options.includeMetadata
    ? {
        analysisId: context.analysisId,
        projectName: context.projectName ?? null,
        commitHash: context.commitHash ?? null,
        status: context.status ?? null,
        createdAt: context.createdAt ?? null,
        completedAt: context.completedAt ?? null,
        exportedAt: new Date().toISOString(),
        totalFindings: findings.length,
        exportedFindings: exported.length,
        summary,
        selectedRules: Array.from(options.selectedRules).sort()
      }
    : undefined;

  if (options.grouping === "byFile") {
    const grouped = new Map<string, ExportedFinding[]>();
    for (const item of exported) {
      const key = item.filePath || "(без файла)";
      const bucket = grouped.get(key);
      if (bucket) {
        bucket.push(item);
      } else {
        grouped.set(key, [item]);
      }
    }

    const files: Record<string, ExportedFinding[]> = {};
    for (const key of Array.from(grouped.keys()).sort((a, b) => a.localeCompare(b))) {
      files[key] = grouped.get(key)!;
    }

    return meta ? { meta, files } : { files };
  }

  if (options.grouping === "byRule") {
    const grouped = new Map<string, ExportedFinding[]>();
    for (const item of exported) {
      const bucket = grouped.get(item.rule);
      if (bucket) {
        bucket.push(item);
      } else {
        grouped.set(item.rule, [item]);
      }
    }

    const rules: Record<string, ExportedFinding[]> = {};
    for (const key of Array.from(grouped.keys()).sort((a, b) => a.localeCompare(b))) {
      rules[key] = grouped.get(key)!;
    }

    return meta ? { meta, rules } : { rules };
  }

  return meta ? { meta, findings: exported } : { findings: exported };
}

export function serializeFindingsExport(
  findings: AnalysisResultDto[],
  options: FindingsExportOptions,
  context: ExportMetadataContext
): string {
  const payload = buildFindingsExportPayload(findings, options, context);
  return JSON.stringify(payload, null, options.prettyPrint ? 2 : 0);
}
