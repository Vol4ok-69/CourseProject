export type AnalysisStatus = "Pending" | "Running" | "Completed" | "Failed";
export type Severity = "Critical" | "Error" | "Warning" | "Info";
export type AnalyzerType = "CSharp" | "Database" | "Sql" | "Security";
export type HistoryClassification =
  | "InitialSync"
  | "RepositoryChanged"
  | "BranchSwitch"
  | "FastForward"
  | "NonFastForwardHistory"
  | "IndependentHistory"
  | "InsufficientEvidence";

export interface PagedResultDto<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface ProblemDetails {
  type?: string | null;
  title?: string | null;
  status?: number | null;
  detail?: string | null;
  instance?: string | null;
  code?: string | null;
  traceId?: string | null;
}

export interface ValidationProblemDetails extends ProblemDetails {
  errors?: Record<string, string[]>;
}

export interface UserDto {
  id: number;
  username: string;
  roleId: number;
  roleName: string;
  projectsCount: number;
  isGitHubConnected: boolean;
}

export interface AuthResponseDto {
  accessToken: string;
}

export interface LoginDto {
  username: string;
  password: string;
}

export interface RegisterDto {
  username: string;
  password: string;
}

export interface ChangeUsernameDto {
  username: string;
}

export interface ChangePasswordDto {
  currentPassword: string;
  newPassword: string;
}

export interface GitHubTokenRequestDto {
  token: string;
}

export interface GitHubIntegrationStatusDto {
  isConnected: boolean;
  gitHubUsername: string | null;
  connectedAt: string | null;
}

export interface BotAccountStatusDto {
  isLinked: boolean;
  botUsername: string | null;
  isNotificationsEnabled: boolean;
  linkedAt: string | null;
}

export interface BotLinkTokenResponseDto {
  token: string;
  expiresAt: string;
  deepLink: string | null;
}

export interface UpdateBotNotificationsDto {
  isEnabled: boolean;
}

export interface ProjectDto {
  id: number;
  name: string;
  repoUrl: string;
  ownerId: number;
}

export interface CreateProjectDto {
  name: string;
  repoUrl: string;
}

export interface UpdateProjectDto {
  name: string;
  repoUrl: string;
}

export interface CommitDto {
  id: number;
  projectId: number;
  commitHash: string;
  commitDate: string;
  message: string | null;
  gitHubUrl: string;
}

export interface CreateCommitDto {
  commitUrl: string;
}

export interface GitHubSyncResultDto {
  added: number;
  skipped: number;
  alreadyCurrent: boolean;
  historyClassification: HistoryClassification | null;
}

export interface CreateProjectAnalysisDto {
  commitId?: number | null;
  commitHash?: string | null;
}

export interface AnalysisResultDto {
  id: number;
  severity: Severity;
  analyzerType: AnalyzerType;
  filePath: string;
  lineNumber: number;
  rule: string;
  message: string;
  recommendation: string | null;
}

export interface AnalysisDto {
  id: number;
  commitId: number;
  status: AnalysisStatus;
  createdAt: string;
  startedAt: string | null;
  completedAt: string | null;
  errorMessage: string | null;
  results: AnalysisResultDto[];
}

export interface AnalysisSummaryDto {
  id: number;
  commitId: number;
  commitHash: string;
  commitDate: string;
  status: AnalysisStatus;
  createdAt: string;
  startedAt: string | null;
  completedAt: string | null;
  errorMessage: string | null;
}

export interface GlobalAnalysisListItemDto {
  id: number;
  projectId: number;
  projectName: string;
  commitId: number;
  commitHash: string;
  commitMessage: string | null;
  commitDate: string;
  status: AnalysisStatus;
  createdAt: string;
  startedAt: string | null;
  completedAt: string | null;
  errorMessage: string | null;
  findingsCount: number;
  criticalCount: number;
  errorCount: number;
  warningCount: number;
  infoCount: number;
}

export interface AnalysisResultsQueryDto {
  severities?: Severity[] | null;
  sortBy?: "severity" | "lineNumber" | "filePath" | "id" | null;
  sortOrder?: "asc" | "desc" | null;
  page?: number;
  pageSize?: number;
}

export interface AnalysisRuleDto {
  id: number;
  code: string;
  name: string;
  description: string | null;
  analyzerType: AnalyzerType;
  defaultSeverity: Severity;
  isActive: boolean;
}

export interface ProjectRuleDto {
  id: number;
  code: string;
  name: string;
  description: string | null;
  analyzerType: AnalyzerType;
  defaultSeverity: Severity;
  isActive: boolean;
  isEnabled: boolean;
}

export interface UpdateProjectRuleDto {
  isEnabled: boolean;
}

export interface UpdateUserDto {
  username: string;
}

export interface UpdateUserRoleDto {
  roleId: number;
}

export interface DashboardSummaryDto {
  projectsCount: number;
  analysesCount: number;
  activeAnalysesCount: number;
  totalFindingsCount: number;
  criticalCount: number;
  errorCount: number;
  warningCount: number;
  infoCount: number;
}

export interface DashboardProjectItemDto {
  id: number;
  name: string;
  repoUrl: string;
  ownerId: number;
  analysesCount: number;
  latestAnalysisId: number | null;
  latestAnalysisStatus: AnalysisStatus | null;
  latestAnalysisAt: string | null;
  latestFindingsCount: number;
  latestCriticalCount: number;
  disabledRulesCount: number;
  lastSyncedBranch: string | null;
  lastSyncedAt: string | null;
}

export interface DashboardOverviewDto {
  summary: DashboardSummaryDto;
  recentProjects: DashboardProjectItemDto[];
  recentAnalyses: GlobalAnalysisListItemDto[];
}
