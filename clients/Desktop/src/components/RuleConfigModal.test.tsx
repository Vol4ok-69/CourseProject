import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError } from "../api/errors";
import * as rulesApi from "../api/rulesApi";
import type { ProjectRuleDto } from "../types/api";
import { RuleConfigModal } from "./RuleConfigModal";

const baseRule: ProjectRuleDto = {
  id: 1,
  code: "CSHARP001",
  name: "Large Class",
  description: "Класс слишком большой",
  analyzerType: "CSharp",
  defaultSeverity: "Warning",
  severityOverride: null,
  effectiveSeverity: "Warning",
  configuration: null,
  defaultConfiguration: {
    maxLines: 800,
    ignoreBlankAndComments: true,
    ignoreGeneratedFiles: true
  },
  effectiveConfiguration: {
    maxLines: 800,
    ignoreBlankAndComments: true,
    ignoreGeneratedFiles: true
  },
  isActive: true,
  isEnabled: true
};

describe("RuleConfigModal", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
  });

  it("renders parameters from defaultConfiguration and saves updated maxLines and severityOverride", async () => {
    const updatedRule: ProjectRuleDto = {
      ...baseRule,
      severityOverride: "Error",
      effectiveSeverity: "Error",
      configuration: { maxLines: 1200, ignoreBlankAndComments: true, ignoreGeneratedFiles: true },
      effectiveConfiguration: { maxLines: 1200, ignoreBlankAndComments: true, ignoreGeneratedFiles: true }
    };
    const updateSpy = vi.spyOn(rulesApi, "updateProjectRule").mockResolvedValueOnce(updatedRule);
    const onSaved = vi.fn();

    render(
      <RuleConfigModal
        project={{ id: 10, name: "NetScope" }}
        rule={baseRule}
        onClose={vi.fn()}
        onSaved={onSaved}
      />
    );

    expect(screen.getByDisplayValue("800")).toBeInTheDocument();

    fireEvent.change(screen.getByLabelText("Уровень критичности"), { target: { value: "Error" } });
    fireEvent.change(screen.getByLabelText("Максимум строк (maxLines)"), {
      target: { value: "1200" }
    });

    fireEvent.click(screen.getByRole("button", { name: "Сохранить" }));

    await waitFor(() => {
      expect(updateSpy).toHaveBeenCalledWith("10", 1, {
        isEnabled: true,
        severityOverride: "Error",
        configuration: {
          maxLines: 1200,
          ignoreBlankAndComments: true,
          ignoreGeneratedFiles: true
        }
      });
      expect(onSaved).toHaveBeenCalledWith(updatedRule);
    });
  });

  it("resets severityOverride and configuration to defaults", async () => {
    const updateSpy = vi.spyOn(rulesApi, "updateProjectRule").mockResolvedValueOnce(baseRule);
    const onSaved = vi.fn();

    render(
      <RuleConfigModal
        project={{ id: 10, name: "NetScope" }}
        rule={{
          ...baseRule,
          severityOverride: "Critical",
          effectiveSeverity: "Critical"
        }}
        onClose={vi.fn()}
        onSaved={onSaved}
      />
    );

    fireEvent.click(screen.getByRole("button", { name: /Сбросить по умолчанию/i }));

    await waitFor(() => {
      expect(updateSpy).toHaveBeenCalledWith("10", 1, {
        isEnabled: true,
        resetSeverityOverride: true,
        resetConfiguration: true
      });
      expect(onSaved).toHaveBeenCalledWith(baseRule);
    });
  });

  it("shows 400 VALIDATION_FAILED errors inside alert", async () => {
    vi.spyOn(rulesApi, "updateProjectRule").mockRejectedValueOnce(
      new ApiError({
        status: 400,
        code: "VALIDATION_FAILED",
        errors: {
          "configuration.maxLines": ["Параметр 'maxLines' должен быть в диапазоне от 50 до 10000."]
        }
      })
    );

    render(
      <RuleConfigModal
        project={{ id: 10, name: "NetScope" }}
        rule={baseRule}
        onClose={vi.fn()}
        onSaved={vi.fn()}
      />
    );

    fireEvent.click(screen.getByRole("button", { name: "Сохранить" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Параметр 'maxLines' должен быть в диапазоне от 50 до 10000."
    );
  });
});
