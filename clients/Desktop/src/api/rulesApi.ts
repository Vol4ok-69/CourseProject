import type { AnalysisRuleDto, ProjectRuleDto, UpdateProjectRuleDto } from "../types/api";
import { encodeSelector } from "../utils/selectorPath";
import { apiClient } from "./apiClient";

export function listProjectRules(projectSelector: string): Promise<ProjectRuleDto[]> {
  return apiClient.get<ProjectRuleDto[]>(
    `/api/projects/${encodeSelector(projectSelector)}/rules`
  );
}

export function getProjectRuleById(
  projectSelector: string,
  ruleId: number
): Promise<ProjectRuleDto> {
  return apiClient.get<ProjectRuleDto>(
    `/api/projects/${encodeSelector(projectSelector)}/rules/${ruleId}`
  );
}

export function updateProjectRule(
  projectSelector: string,
  ruleId: number,
  dto: UpdateProjectRuleDto
): Promise<ProjectRuleDto> {
  return apiClient.put<ProjectRuleDto>(
    `/api/projects/${encodeSelector(projectSelector)}/rules/${ruleId}`,
    dto
  );
}

export function getGlobalRuleById(ruleId: number): Promise<AnalysisRuleDto> {
  return apiClient.get<AnalysisRuleDto>(`/api/rules/${ruleId}`);
}
