import type {
  AnalysisComparisonDto,
  AnalysisDto,
  AnalysisResultDto,
  AnalysisResultsQueryDto,
  AnalysisStatus,
  AnalysisSummaryDto,
  CreateProjectAnalysisDto,
  DeleteAnalysesResultDto,
  GlobalAnalysisListItemDto,
  PagedResultDto
} from "../types/api";
import { encodeSelector } from "../utils/selectorPath";
import { apiClient } from "./apiClient";

export interface ListGlobalAnalysesParams {
  projectId?: number;
  status?: AnalysisStatus;
  all?: boolean;
  page?: number;
  pageSize?: number;
}

export interface ListProjectAnalysesParams {
  page?: number;
  pageSize?: number;
}

export function listGlobalAnalyses(
  params?: ListGlobalAnalysesParams
): Promise<PagedResultDto<GlobalAnalysisListItemDto>> {
  const search = new URLSearchParams();
  if (params?.projectId !== undefined) {
    search.set("projectId", String(params.projectId));
  }
  if (params?.status) {
    search.set("status", params.status);
  }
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
  return apiClient.get<PagedResultDto<GlobalAnalysisListItemDto>>(
    `/api/analyses${query ? `?${query}` : ""}`
  );
}

export function listProjectAnalyses(
  projectSelector: string,
  params?: ListProjectAnalysesParams
): Promise<PagedResultDto<AnalysisSummaryDto>> {
  const search = new URLSearchParams();
  if (params?.page !== undefined) {
    search.set("page", String(params.page));
  }
  if (params?.pageSize !== undefined) {
    search.set("pageSize", String(params.pageSize));
  }
  const query = search.toString();
  return apiClient.get<PagedResultDto<AnalysisSummaryDto>>(
    `/api/projects/${encodeSelector(projectSelector)}/analyses${query ? `?${query}` : ""}`
  );
}

export function getProjectLatestAnalysis(projectSelector: string): Promise<AnalysisDto> {
  return apiClient.get<AnalysisDto>(
    `/api/projects/${encodeSelector(projectSelector)}/analyses/latest`
  );
}

export function getProjectAnalysisById(
  projectSelector: string,
  analysisId: number
): Promise<AnalysisDto> {
  return apiClient.get<AnalysisDto>(
    `/api/projects/${encodeSelector(projectSelector)}/analyses/${analysisId}`
  );
}

export function getAnalysisById(analysisId: number): Promise<AnalysisDto> {
  return apiClient.get<AnalysisDto>(`/api/analyses/${analysisId}`);
}

export function enqueueProjectAnalysis(
  projectSelector: string,
  dto?: CreateProjectAnalysisDto
): Promise<AnalysisDto> {
  return apiClient.post<AnalysisDto>(
    `/api/projects/${encodeSelector(projectSelector)}/analyses`,
    dto ?? {}
  );
}

export function queryAnalysisResults(
  analysisId: number,
  query: AnalysisResultsQueryDto
): Promise<PagedResultDto<AnalysisResultDto>> {
  return apiClient.query<PagedResultDto<AnalysisResultDto>>(
    `/api/analyses/${analysisId}/results`,
    query
  );
}

export function deleteProjectAnalysis(
  projectSelector: string,
  analysisId: number
): Promise<void> {
  return apiClient.del<void>(
    `/api/projects/${encodeSelector(projectSelector)}/analyses/${analysisId}`
  );
}

export function deleteFailedProjectAnalyses(
  projectSelector: string
): Promise<DeleteAnalysesResultDto> {
  return apiClient.del<DeleteAnalysesResultDto>(
    `/api/projects/${encodeSelector(projectSelector)}/analyses?status=Failed`
  );
}

export function deleteGlobalAnalysis(analysisId: number): Promise<void> {
  return apiClient.del<void>(`/api/analyses/${analysisId}`);
}

export interface CompareProjectAnalysesParams {
  baseAnalysisId?: number;
  targetAnalysisId?: number;
  baseCommit?: string;
  targetCommit?: string;
}

export function compareProjectAnalyses(
  projectSelector: string,
  params: CompareProjectAnalysesParams
): Promise<AnalysisComparisonDto> {
  const search = new URLSearchParams();
  if (params.baseAnalysisId !== undefined) {
    search.set("baseAnalysisId", String(params.baseAnalysisId));
  }
  if (params.targetAnalysisId !== undefined) {
    search.set("targetAnalysisId", String(params.targetAnalysisId));
  }
  if (params.baseCommit !== undefined) {
    search.set("baseCommit", params.baseCommit);
  }
  if (params.targetCommit !== undefined) {
    search.set("targetCommit", params.targetCommit);
  }
  const query = search.toString();
  return apiClient.get<AnalysisComparisonDto>(
    `/api/projects/${encodeSelector(projectSelector)}/analyses/compare${query ? `?${query}` : ""}`
  );
}
