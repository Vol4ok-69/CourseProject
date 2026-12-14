import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import * as analysesApi from "../api/analysesApi";
import type { AnalysisDto } from "../types/api";
import * as fileExport from "../utils/fileExport";
import { ExportFindingsModal } from "./ExportFindingsModal";

const sampleAnalysis: AnalysisDto = {
  id: 55,
  commitId: 10,
  status: "Completed",
  createdAt: "2026-12-14T10:00:00Z",
  startedAt: "2026-12-14T10:00:01Z",
  completedAt: "2026-12-14T10:00:05Z",
  errorMessage: null,
  results: [
    {
      id: 1,
      filePath: "src/Auth.cs",
      lineNumber: 12,
      columnNumber: 4,
      diagnosticCode: null,
      rule: "SEC001",
      message: "Secret detected",
      severity: "Critical",
      recommendation: "Move to env",
      analyzerType: "Security"
    },
    {
      id: 2,
      filePath: "src/Program.cs",
      lineNumber: 30,
      columnNumber: 8,
      diagnosticCode: "CS0168",
      rule: "CSHARP010",
      message: "Unused local",
      severity: "Warning",
      recommendation: "Remove",
      analyzerType: "CSharp"
    }
  ]
};

describe("ExportFindingsModal", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    vi.spyOn(analysesApi, "getAnalysisById").mockResolvedValue(sampleAnalysis);
  });

  it("unchecking a rule updates count and copies JSON with only selected rules", async () => {
    const copySpy = vi.spyOn(fileExport, "copyTextToClipboard").mockResolvedValue(true);
    const onToast = vi.fn();

    render(
      <ExportFindingsModal
        analysisId={55}
        projectName="NetScope"
        commitHash="abcdef123456"
        onClose={vi.fn()}
        onToast={onToast}
      />
    );

    expect(await screen.findByText("SEC001")).toBeInTheDocument();
    expect(screen.getByText(/В экспорт попадёт:/)).toHaveTextContent("2 из 2");

    const csharpCheckbox = screen.getByRole("checkbox", { name: /CSHARP010/ });
    fireEvent.click(csharpCheckbox);

    await waitFor(() => {
      expect(screen.getByText(/В экспорт попадёт:/)).toHaveTextContent("1 из 2");
    });

    fireEvent.click(screen.getByRole("button", { name: "Копировать JSON" }));

    await waitFor(() => {
      expect(copySpy).toHaveBeenCalledTimes(1);
    });

    const copiedText = copySpy.mock.calls[0][0];
    const parsed = JSON.parse(copiedText) as {
      meta: { exportedFindings: number; selectedRules: string[] };
      findings: Array<{ rule: string }>;
    };

    expect(parsed.meta.exportedFindings).toBe(1);
    expect(parsed.meta.selectedRules).toEqual(["SEC001"]);
    expect(parsed.findings).toHaveLength(1);
    expect(parsed.findings[0].rule).toBe("SEC001");
    expect(onToast).toHaveBeenCalledWith("JSON скопирован (1 замечаний)");
  });
});
