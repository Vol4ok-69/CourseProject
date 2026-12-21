import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type { AnalysisComparisonDto } from "../types/api";
import { AnalysisComparisonPanel } from "./AnalysisComparisonPanel";

const sampleComparison: AnalysisComparisonDto = {
  baseAnalysis: {
    id: 10,
    commitId: 1,
    commitHash: "aaaa1111bbbb2222",
    commitDate: "2026-12-01T10:00:00Z",
    completedAt: "2026-12-01T10:01:00Z",
    findingsCount: 1
  },
  targetAnalysis: {
    id: 12,
    commitId: 2,
    commitHash: "cccc3333dddd4444",
    commitDate: "2026-12-02T10:00:00Z",
    completedAt: "2026-12-02T10:01:00Z",
    findingsCount: 2
  },
  summary: {
    baseTotalCount: 1,
    targetTotalCount: 2,
    addedCount: 1,
    resolvedCount: 1,
    unchangedCount: 1,
    netDelta: 0,
    addedBySeverity: { critical: 1, error: 0, warning: 0, info: 0 },
    resolvedBySeverity: { critical: 0, error: 1, warning: 0, info: 0 },
    unchangedBySeverity: { critical: 0, error: 0, warning: 1, info: 0 }
  },
  added: [
    {
      id: 101,
      filePath: "src/New.cs",
      lineNumber: 5,
      rule: "SQL001",
      message: "Unsafe SQL",
      severity: "Critical",
      recommendation: "Use parameters",
      analyzerType: "Sql"
    }
  ],
  resolved: [
    {
      id: 102,
      filePath: "src/Fixed.cs",
      lineNumber: 8,
      rule: "SEC004",
      message: "Weak hash",
      severity: "Error",
      recommendation: "Use SHA256",
      analyzerType: "Security"
    }
  ],
  unchanged: [
    {
      id: 103,
      filePath: "src/Keep.cs",
      lineNumber: 20,
      rule: "CSHARP001",
      message: "Large class",
      severity: "Warning",
      recommendation: "Split class",
      analyzerType: "CSharp"
    }
  ]
};

describe("AnalysisComparisonPanel", () => {
  it("renders summary, switches tabs, selects finding, triggers Prompt Builder, and closes", () => {
    const onSelectFinding = vi.fn();
    const onOpenPromptBuilder = vi.fn();
    const onClose = vi.fn();

    render(
      <AnalysisComparisonPanel
        comparison={sampleComparison}
        onSelectFinding={onSelectFinding}
        onOpenPromptBuilder={onOpenPromptBuilder}
        onClose={onClose}
      />
    );

    expect(screen.getByText("Сравнение отчётов")).toBeInTheDocument();
    expect(screen.getByText("SQL001")).toBeInTheDocument();

    fireEvent.click(screen.getByText("SQL001"));
    expect(onSelectFinding).toHaveBeenCalledWith(sampleComparison.added[0]);

    fireEvent.click(screen.getByRole("button", { name: /Собрать промпт по новым \(1\)/ }));
    expect(onOpenPromptBuilder).toHaveBeenCalledWith(sampleComparison.added);

    fireEvent.click(screen.getByRole("tab", { name: /Исправленные \(1\)/ }));
    expect(screen.getByText("SEC004")).toBeInTheDocument();

    fireEvent.click(screen.getByRole("tab", { name: /Оставшиеся \(1\)/ }));
    expect(screen.getByText("CSHARP001")).toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: "Закрыть сравнение" }));
    expect(onClose).toHaveBeenCalled();
  });
});
