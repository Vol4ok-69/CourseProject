import type {
  CreateProjectDto,
  GitHubSyncResultDto,
  PagedResultDto,
  ProjectDto,
  UpdateProjectDto
} from "../types/api";
import { encodeSelector } from "../utils/selectorPath";
import { apiClient } from "./apiClient";

export interface ListProjectsParams {
  all?: boolean;
  page?: number;
  pageSize?: number;
}

export function listProjects(params?: ListProjectsParams): Promise<PagedResultDto<ProjectDto>> {
  const search = new URLSearchParams();
  if (params?.all === true) {
    search.set("all", "true");
  }
  if (params?.page !== undefined) {
    search.set("page", String(params.page));
  }
  if (params?.pageSize !== undefined) {
    search.set("pageSize", String(params.pageSize));
  }
  const query = search.toString();
  return apiClient.get<PagedResultDto<ProjectDto>>(`/api/projects${query ? `?${query}` : ""}`);
}

export function getProject(projectSelector: string): Promise<ProjectDto> {
  return apiClient.get<ProjectDto>(`/api/projects/${encodeSelector(projectSelector)}`);
}

export function createProject(dto: CreateProjectDto): Promise<ProjectDto> {
  return apiClient.post<ProjectDto>("/api/projects", dto);
}

export function updateProject(projectSelector: string, dto: UpdateProjectDto): Promise<ProjectDto> {
  return apiClient.put<ProjectDto>(`/api/projects/${encodeSelector(projectSelector)}`, dto);
}

export function deleteProject(projectSelector: string): Promise<void> {
  return apiClient.del<void>(`/api/projects/${encodeSelector(projectSelector)}`);
}

export function syncProjectGitHub(projectSelector: string): Promise<GitHubSyncResultDto> {
  return apiClient.post<GitHubSyncResultDto>(
    `/api/projects/${encodeSelector(projectSelector)}/github/sync`
  );
}
