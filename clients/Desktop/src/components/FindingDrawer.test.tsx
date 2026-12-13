import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import * as runtime from "../api/runtime";
import type { AnalysisResultDto } from "../types/api";
import { FindingDrawer } from "./FindingDrawer";

const sampleFinding: AnalysisResultDto = {
  id: 77,
  severity: "Critical",
  analyzerType: "CSharp",
  filePath: "src/Backend/Program.cs",
  lineNumber: 42,
  rule: "NS001",
  message: "Обнаружена потенциальная уязвимость.",
  recommendation: "Используйте безопасный API."
};

describe("FindingDrawer", () => {
  const openExternalUrlSpy = vi.spyOn(runtime, "openExternalUrl").mockResolvedValue(undefined);

  beforeEach(() => {
    openExternalUrlSpy.mockClear();
  });

  it("renders rule, analyzerType, location, message, and recommendation", () => {
    render(
      <FindingDrawer
        finding={sampleFinding}
        projectId={1}
        projectName="NetScope"
        repoUrl="https://github.com/owner/repo"
        commitId={5}
        commitHash="abcdef1234567890"
        onClose={vi.fn()}
        onToast={vi.fn()}
      />
    );

    expect(screen.getAllByText("NS001").length).toBeGreaterThanOrEqual(1);
    expect(screen.getByText("CSharp Analyzer")).toBeInTheDocument();
    expect(screen.getByText("src/Backend/Program.cs")).toBeInTheDocument();
    expect(screen.getByText(/Строка 42/)).toBeInTheDocument();
    expect(screen.getByText("Обнаружена потенциальная уязвимость.")).toBeInTheDocument();
    expect(screen.getByText("Используйте безопасный API.")).toBeInTheDocument();
  });

  it("copies file path with line number to clipboard and notifies via toast", async () => {
    const writeText = vi.fn().mockResolvedValue(undefined);
    Object.defineProperty(navigator, "clipboard", {
      value: { writeText },
      configurable: true
    });
    const onToast = vi.fn();

    render(
      <FindingDrawer
        finding={sampleFinding}
        repoUrl="https://github.com/owner/repo"
        commitHash="abcdef1234567890"
        onClose={vi.fn()}
        onToast={onToast}
      />
    );

    fireEvent.click(screen.getByRole("button", { name: /Копировать путь/i }));

    await waitFor(() => {
      expect(writeText).toHaveBeenCalledWith("src/Backend/Program.cs:42");
      expect(onToast).toHaveBeenCalledWith("Путь скопирован.");
    });
  });

  it("opens the GitHub blob URL via openExternalUrl", async () => {
    render(
      <FindingDrawer
        finding={sampleFinding}
        repoUrl="https://github.com/owner/repo.git"
        commitHash="abcdef1234567890"
        onClose={vi.fn()}
        onToast={vi.fn()}
      />
    );

    fireEvent.click(screen.getByRole("button", { name: /Открыть на GitHub/i }));

    await waitFor(() => {
      expect(openExternalUrlSpy).toHaveBeenCalledWith(
        "https://github.com/owner/repo/blob/abcdef1234567890/src/Backend/Program.cs#L42"
      );
    });
  });

  it("renders diagnosticCode and columnNumber and copies path:line:col", async () => {
    const writeText = vi.fn().mockResolvedValue(undefined);
    Object.defineProperty(navigator, "clipboard", {
      value: { writeText },
      configurable: true
    });
    const onToast = vi.fn();

    render(
      <FindingDrawer
        finding={{
          ...sampleFinding,
          columnNumber: 13,
          diagnosticCode: "CS0161"
        }}
        repoUrl="https://github.com/owner/repo"
        commitHash="abcdef1234567890"
        onClose={vi.fn()}
        onToast={onToast}
      />
    );

    expect(screen.getAllByText("CS0161").length).toBeGreaterThanOrEqual(1);
    expect(screen.getByText(/Строка 42, столбец 13/)).toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: /Копировать путь/i }));

    await waitFor(() => {
      expect(writeText).toHaveBeenCalledWith("src/Backend/Program.cs:42:13");
      expect(onToast).toHaveBeenCalledWith("Путь скопирован.");
    });
  });
});
