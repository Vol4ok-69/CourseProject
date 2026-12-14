import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import * as analysesApi from "../api/analysesApi";
import type { GlobalAnalysisListItemDto } from "../types/api";
import { AnalysesPage } from "./AnalysesPage";

const completedAnalysis: GlobalAnalysisListItemDto = {
  id: 101,
  projectId: 1,
  projectName: "Alpha",
  commitId: 10,
  commitHash: "abcdef1234567890",
  commitMessage: "Fix bug",
  commitDate: "2026-12-14T10:00:00Z",
  status: "Completed",
  createdAt: "2026-12-14T10:01:00Z",
  startedAt: "2026-12-14T10:01:01Z",
  completedAt: "2026-12-14T10:01:05Z",
  errorMessage: null,
  findingsCount: 0,
  criticalCount: 0,
  errorCount: 0,
  warningCount: 0,
  infoCount: 0
};

const runningAnalysis: GlobalAnalysisListItemDto = {
  ...completedAnalysis,
  id: 102,
  status: "Running",
  completedAt: null
};

describe("AnalysesPage", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    vi.spyOn(analysesApi, "queryAnalysisResults").mockResolvedValue({
      items: [],
      totalCount: 0,
      page: 1,
      pageSize: 20
    });
  });

  it("disables delete for Running analysis and deletes Completed analysis via modal", async () => {
    const listSpy = vi.spyOn(analysesApi, "listGlobalAnalyses");
    listSpy.mockResolvedValueOnce({
      items: [completedAnalysis, runningAnalysis],
      totalCount: 2,
      page: 1,
      pageSize: 20
    });
    listSpy.mockResolvedValueOnce({
      items: [runningAnalysis],
      totalCount: 1,
      page: 1,
      pageSize: 20
    });

    const deleteSpy = vi.spyOn(analysesApi, "deleteGlobalAnalysis").mockResolvedValueOnce();
    const onToast = vi.fn();

    render(<AnalysesPage isAdmin={false} onOpenProject={vi.fn()} onToast={onToast} />);

    const deleteCompletedBtn = await screen.findByRole("button", { name: "Удалить анализ #101" });
    const deleteRunningBtn = screen.getByRole("button", { name: "Удалить анализ #102" });

    expect(deleteCompletedBtn).not.toBeDisabled();
    expect(deleteRunningBtn).toBeDisabled();

    fireEvent.click(deleteCompletedBtn);

    const confirmBtn = await screen.findByRole("button", { name: "Удалить анализ" });
    fireEvent.click(confirmBtn);

    await waitFor(() => {
      expect(deleteSpy).toHaveBeenCalledWith(101);
      expect(onToast).toHaveBeenCalledWith("Анализ #101 удалён");
    });
  });
});
