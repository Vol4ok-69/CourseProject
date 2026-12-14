import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { AnalysisDto } from "../types/api";
import { PromptBuilderModal } from "./PromptBuilderModal";

const mockGetAnalysisById = vi.fn();
const mockCopyTextToClipboard = vi.fn();
const mockSaveTextFile = vi.fn();

vi.mock("../api/analysesApi", () => ({
  getAnalysisById: (...args: unknown[]) => mockGetAnalysisById(...args)
}));

vi.mock("../utils/fileExport", async () => {
  const actual = await vi.importActual<typeof import("../utils/fileExport")>("../utils/fileExport");
  return {
    ...actual,
    copyTextToClipboard: (...args: unknown[]) => mockCopyTextToClipboard(...args),
    saveTextFile: (...args: unknown[]) => mockSaveTextFile(...args)
  };
});

const sampleAnalysis: AnalysisDto = {
  id: 24,
  projectId: 1,
  commitId: 10,
  commitHash: "4fc2c49abcdef",
  status: "Completed",
  createdAt: "2026-12-14T10:00:00Z",
  completedAt: "2026-12-14T10:01:00Z",
  errorMessage: null,
  results: [
    {
      id: 1,
      rule: "CSHARP010",
      diagnosticCode: "CS0168",
      analyzerType: "CSharp",
      severity: "Error",
      filePath: "src/Services/ProjectService.cs",
      lineNumber: 84,
      columnNumber: 19,
      message: "Неиспользуемая переменная ex",
      recommendation: "Удалите переменную"
    },
    {
      id: 2,
      rule: "SEC001",
      diagnosticCode: null,
      analyzerType: "Security",
      severity: "Critical",
      filePath: "src/Auth/TokenProvider.cs",
      lineNumber: 15,
      columnNumber: 5,
      message: "Захардкоженный секрет",
      recommendation: "Используйте конфигурацию"
    }
  ]
};

describe("PromptBuilderModal", () => {
  beforeEach(() => {
    window.localStorage.clear();
    mockGetAnalysisById.mockReset();
    mockCopyTextToClipboard.mockReset();
    mockSaveTextFile.mockReset();
    mockGetAnalysisById.mockResolvedValue(sampleAnalysis);
    mockCopyTextToClipboard.mockResolvedValue(true);
    mockSaveTextFile.mockResolvedValue("saved");
  });

  it("live-updates prompt preview on guardrail toggle, applies preset, and copies prompt", async () => {
    const onClose = vi.fn();
    const onToast = vi.fn();

    render(
      <PromptBuilderModal
        analysisId={24}
        projectName="NetScope"
        commitHash="4fc2c49abcdef"
        onClose={onClose}
        onToast={onToast}
      />
    );

    const preview = (await screen.findByLabelText("Предпросмотр промпта")) as HTMLTextAreaElement;
    expect(preview.value).toContain("`git commit`");
    expect(preview.value).toContain("`CSHARP010`");
    expect(preview.value).toContain("`SEC001`");

    fireEvent.click(screen.getByRole("tab", { name: "Ограничения" }));

    const noCommitCheckbox = screen.getByLabelText("Без git commit") as HTMLInputElement;
    expect(noCommitCheckbox.checked).toBe(true);

    fireEvent.click(noCommitCheckbox);
    expect(noCommitCheckbox.checked).toBe(false);
    expect(preview.value).not.toContain("`git commit`");
    expect(preview.value).toContain("`git push`");

    fireEvent.change(screen.getByLabelText("Пресет промпта"), {
      target: { value: "plan-first" }
    });
    expect(preview.value).toContain("составь план исправлений без редактирования кода");
    expect(preview.value).toContain("`git commit`");

    fireEvent.click(screen.getByRole("button", { name: /Копировать промпт/i }));
    await waitFor(() => {
      expect(mockCopyTextToClipboard).toHaveBeenCalledWith(preview.value);
      expect(onToast).toHaveBeenCalledWith(expect.stringMatching(/Промпт скопирован \(2 замечаний/));
    });
  });

  it("toggles entire folder and updates indeterminate state in Files tree tab", async () => {
    render(
      <PromptBuilderModal
        analysisId={24}
        projectName="NetScope"
        commitHash="4fc2c49abcdef"
        onClose={vi.fn()}
      />
    );

    const preview = (await screen.findByLabelText("Предпросмотр промпта")) as HTMLTextAreaElement;
    expect(preview.value).toContain("src/Services/ProjectService.cs");
    expect(preview.value).toContain("src/Auth/TokenProvider.cs");

    fireEvent.click(screen.getByRole("tab", { name: /Файлы/ }));

    const srcCheckbox = screen.getByLabelText("Папка src") as HTMLInputElement;
    expect(srcCheckbox.checked).toBe(true);
    expect(srcCheckbox.indeterminate).toBe(false);

    fireEvent.click(srcCheckbox);
    expect(srcCheckbox.checked).toBe(false);
    expect(preview.value).not.toContain("src/Services/ProjectService.cs");
    expect(preview.value).not.toContain("src/Auth/TokenProvider.cs");

    fireEvent.click(srcCheckbox);
    expect(srcCheckbox.checked).toBe(true);

    fireEvent.click(screen.getByLabelText("Развернуть папку src"));
    fireEvent.click(screen.getByLabelText("Развернуть папку Services"));

    const fileCheckbox = screen.getByLabelText(
      "Файл src/Services/ProjectService.cs"
    ) as HTMLInputElement;
    fireEvent.click(fileCheckbox);

    expect(srcCheckbox.checked).toBe(false);
    expect(srcCheckbox.indeterminate).toBe(true);
    expect(preview.value).not.toContain("src/Services/ProjectService.cs");
    expect(preview.value).toContain("src/Auth/TokenProvider.cs");
  });
});
