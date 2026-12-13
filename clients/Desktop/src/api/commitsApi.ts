import type { CommitDto, CreateCommitDto, PagedResultDto } from "../types/api";
import { encodeSelector } from "../utils/selectorPath";
import { apiClient } from "./apiClient";

export interface ListCommitsParams {
  page?: number;
  pageSize?: number;
}

export function listCommits(
  projectSelector: string,
  params?: ListCommitsParams
): Promise<PagedResultDto<CommitDto>> {
  const search = new URLSearchParams();
  if (params?.page !== undefined) {
    search.set("page", String(params.page));
  }
  if (params?.pageSize !== undefined) {
    search.set("pageSize", String(params.pageSize));
  }
  const query = search.toString();
  return apiClient.get<PagedResultDto<CommitDto>>(
    `/api/projects/${encodeSelector(projectSelector)}/commits${query ? `?${query}` : ""}`
  );
}

export function getCommit(projectSelector: string, commitSelector: string): Promise<CommitDto> {
  return apiClient.get<CommitDto>(
    `/api/projects/${encodeSelector(projectSelector)}/commits/${encodeSelector(commitSelector)}`
  );
}

export function createCommit(projectSelector: string, dto: CreateCommitDto): Promise<CommitDto> {
  return apiClient.post<CommitDto>(
    `/api/projects/${encodeSelector(projectSelector)}/commits`,
    dto
  );
}
