import type { components } from "./generated/api.g";

type Schemas = components["schemas"];
type RequiredFields<T> = { [K in keyof T]-?: T[K] };

export type AnalysisStatus = Schemas["AnalysisStatus"];
export type Severity = Schemas["Severity"];
export type AnalyzerType = Schemas["AnalyzerType"];
export type HistoryClassification = Schemas["HistoryClassification"];
export type BotNotificationType = Schemas["BotNotificationType"];

export interface PagedResultDto<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export type ProblemDetails = Schemas["ProblemDetails"];
export type ValidationProblemDetails = Schemas["ValidationProblemDetails"];

export type UserDto = RequiredFields<Schemas["UserDto"]>;
export type AuthResponseDto = RequiredFields<Schemas["AuthResponseDto"]>;
export type LoginDto = Schemas["LoginDto"];
export type RegisterDto = Schemas["RegisterDto"];
export type ChangeUsernameDto = Schemas["ChangeUsernameDto"];
export type ChangePasswordDto = Schemas["ChangePasswordDto"];

export type GitHubTokenRequestDto = Schemas["GitHubTokenRequestDto"];
export type GitHubIntegrationStatusDto = RequiredFields<Schemas["GitHubIntegrationStatusDto"]>;

export type BotAccountStatusDto = RequiredFields<Schemas["BotAccountStatusDto"]>;
export type BotLinkTokenResponseDto = RequiredFields<Schemas["BotLinkTokenResponseDto"]>;
export type UpdateBotNotificationsDto = Schemas["UpdateBotNotificationsDto"];

export type ProjectDto = RequiredFields<Schemas["ProjectDto"]>;
export type CreateProjectDto = Schemas["CreateProjectDto"];
export type UpdateProjectDto = Schemas["UpdateProjectDto"];

export type CommitDto = RequiredFields<Schemas["CommitDto"]>;
export type CreateCommitDto = Schemas["CreateCommitDto"];
export type GitHubSyncResultDto = RequiredFields<Schemas["GitHubSyncResultDto"]>;

export type CreateProjectAnalysisDto = Schemas["CreateProjectAnalysisDto"];
export type AnalysisResultDto = Omit<
  RequiredFields<Schemas["AnalysisResultDto"]>,
  "columnNumber" | "diagnosticCode"
> & {
  columnNumber?: number | null;
  diagnosticCode?: string | null;
};
export type AnalysisDto = Omit<RequiredFields<Schemas["AnalysisDto"]>, "results"> & {
  results: AnalysisResultDto[];
};
export type AnalysisSummaryDto = RequiredFields<Schemas["AnalysisSummaryDto"]>;
export type GlobalAnalysisListItemDto = RequiredFields<Schemas["GlobalAnalysisListItemDto"]>;
export type AnalysisResultsQueryDto = Schemas["AnalysisResultsQueryDto"];
export type DeleteAnalysesResultDto = RequiredFields<Schemas["DeleteAnalysesResultDto"]>;
export type SeverityCountsDto = RequiredFields<Schemas["SeverityCountsDto"]>;
export type AnalysisComparisonEndpointDto = RequiredFields<Schemas["AnalysisComparisonEndpointDto"]>;
export type AnalysisComparisonSummaryDto = Omit<
  RequiredFields<Schemas["AnalysisComparisonSummaryDto"]>,
  "addedBySeverity" | "resolvedBySeverity" | "unchangedBySeverity"
> & {
  addedBySeverity: SeverityCountsDto;
  resolvedBySeverity: SeverityCountsDto;
  unchangedBySeverity: SeverityCountsDto;
};
export type AnalysisComparisonDto = Omit<
  RequiredFields<Schemas["AnalysisComparisonDto"]>,
  "baseAnalysis" | "targetAnalysis" | "summary" | "added" | "resolved" | "unchanged"
> & {
  baseAnalysis: AnalysisComparisonEndpointDto;
  targetAnalysis: AnalysisComparisonEndpointDto;
  summary: AnalysisComparisonSummaryDto;
  added: AnalysisResultDto[];
  resolved: AnalysisResultDto[];
  unchanged: AnalysisResultDto[];
};

export type AnalysisRuleDto = RequiredFields<Schemas["AnalysisRuleDto"]>;
export type ProjectRuleDto = Omit<
  RequiredFields<Schemas["ProjectRuleDto"]>,
  "configuration" | "defaultConfiguration" | "effectiveConfiguration"
> & {
  configuration: Record<string, unknown> | null;
  defaultConfiguration: Record<string, unknown> | null;
  effectiveConfiguration: Record<string, unknown> | null;
};
export type UpdateProjectRuleDto = Omit<Schemas["UpdateProjectRuleDto"], "configuration"> & {
  configuration?: Record<string, unknown> | null;
};

export type UpdateUserDto = Schemas["UpdateUserDto"];
export type UpdateUserRoleDto = Schemas["UpdateUserRoleDto"];

export type DashboardSummaryDto = RequiredFields<Schemas["DashboardSummaryDto"]>;
export type DashboardProjectItemDto = RequiredFields<Schemas["DashboardProjectItemDto"]>;
export type DashboardOverviewDto = {
  summary: DashboardSummaryDto;
  recentProjects: DashboardProjectItemDto[];
  recentAnalyses: GlobalAnalysisListItemDto[];
};

export type { components, operations, paths } from "./generated/api.g";
