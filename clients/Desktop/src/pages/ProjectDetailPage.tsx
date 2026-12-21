import {
  Activity,
  AlertCircle,
  ArrowLeft,
  ArrowLeftRight,
  ChevronLeft,
  ChevronRight,
  ExternalLink,
  FolderGit2,
  GitCommitHorizontal,
  GitCompareArrows,
  Loader2,
  Pencil,
  Plus,
  RefreshCw,
  Settings,
  ShieldCheck,
  Trash2,
  X,
  Zap
} from "lucide-react";
import { useCallback, useEffect, useRef, useState, type FormEvent } from "react";
import {
  compareProjectAnalyses,
  deleteFailedProjectAnalyses,
  deleteProjectAnalysis,
  enqueueProjectAnalysis,
  getProjectAnalysisById,
  listProjectAnalyses
} from "../api/analysesApi";
import { createCommit, listCommits } from "../api/commitsApi";
import { formatApiError } from "../api/errors";
import { deleteProject, getProject, syncProjectGitHub, updateProject } from "../api/projectsApi";
import { listProjectRules, updateProjectRule } from "../api/rulesApi";
import { openExternalUrl } from "../api/runtime";
import { AnalysisComparisonPanel } from "../components/AnalysisComparisonPanel";
import { AnalysisResultsPanel } from "../components/AnalysisResultsPanel";
import { FindingDrawer } from "../components/FindingDrawer";
import { PromptBuilderModal } from "../components/PromptBuilderModal";
import { RuleConfigModal } from "../components/RuleConfigModal";
import { SeverityBadge } from "../components/SeverityBadge";
import { StatusBadge } from "../components/StatusBadge";
import type {
  AnalysisComparisonDto,
  AnalysisDto,
  AnalysisResultDto,
  AnalysisSummaryDto,
  CommitDto,
  CreateProjectAnalysisDto,
  GitHubSyncResultDto,
  PagedResultDto,
  ProjectDto,
  ProjectRuleDto
} from "../types/api";
import type { ProjectTab } from "../types/ui";
import { formatDateTime, isValidGitHubRepoUrl, shortCommitHash } from "../utils/format";

interface ProjectDetailPageProps {
  projectId: number;
  initialProject?: ProjectDto | null;
  projectTab: ProjectTab;
  onBack: () => void;
  onTabChange: (tab: ProjectTab) => void;
  onProjectUpdated: (project: ProjectDto) => void;
  onProjectDeleted: (projectId: number) => void;
  onToast: (message: string) => void;
}

const COMMITS_PAGE_SIZE = 20;
const ANALYSES_PAGE_SIZE = 20;
const POLL_INTERVAL_MS = 4500;

export function ProjectDetailPage({
  projectId,
  initialProject = null,
  projectTab,
  onBack,
  onTabChange,
  onProjectUpdated,
  onProjectDeleted,
  onToast
}: ProjectDetailPageProps) {
  const [project, setProject] = useState<ProjectDto | null>(initialProject);
  const [loadingProject, setLoadingProject] = useState(!initialProject);
  const [projectError, setProjectError] = useState<string | null>(null);

  const [syncing, setSyncing] = useState(false);
  const [syncSummary, setSyncSummary] = useState<GitHubSyncResultDto | null>(null);
  const [commitsRefreshKey, setCommitsRefreshKey] = useState(0);
  const [analysesRefreshKey, setAnalysesRefreshKey] = useState(0);
  const [preferredAnalysisId, setPreferredAnalysisId] = useState<number | null>(null);

  const [showEditModal, setShowEditModal] = useState(false);
  const [showDeleteModal, setShowDeleteModal] = useState(false);
  const [showEnqueueModal, setShowEnqueueModal] = useState(false);

  const loadProject = useCallback(async () => {
    setLoadingProject(true);
    setProjectError(null);
    try {
      const data = await getProject(String(projectId));
      setProject(data);
    } catch (err) {
      setProjectError(formatApiError(err));
    } finally {
      setLoadingProject(false);
    }
  }, [projectId]);

  useEffect(() => {
    if (initialProject && initialProject.id === projectId) {
      setProject(initialProject);
      setLoadingProject(false);
      setProjectError(null);
    } else {
      void loadProject();
    }
  }, [projectId, initialProject, loadProject]);

  const handleSync = async () => {
    if (!project) {
      return;
    }
    setSyncing(true);
    setSyncSummary(null);
    try {
      const result = await syncProjectGitHub(String(project.id));
      setSyncSummary(result);
      setCommitsRefreshKey((k) => k + 1);
      onToast(
        result.alreadyCurrent
          ? "Репозиторий уже актуален, новых коммитов нет."
          : `Синхронизация завершена: добавлено ${result.added}, пропущено ${result.skipped}.`
      );
    } catch (err) {
      onToast(formatApiError(err));
    } finally {
      setSyncing(false);
    }
  };

  if (loadingProject && !project) {
    return (
      <div className="loading-panel" style={{ marginTop: 28 }}>
        <Loader2 size={18} className="spin" />
        <span>Загрузка проекта…</span>
      </div>
    );
  }

  if (projectError && !project) {
    return (
      <div style={{ marginTop: 28 }}>
        <div className="alert-error" role="alert">
          <AlertCircle size={16} />
          <span>{projectError}</span>
        </div>
        <button type="button" className="gh-button" style={{ marginTop: 12 }} onClick={onBack}>
          <ArrowLeft size={14} /> Все проекты
        </button>
      </div>
    );
  }

  if (!project) {
    return null;
  }

  return (
    <>
      <div className="repo-heading">
        <div className="repo-title-line">
          <div className="repo-avatar">
            <FolderGit2 size={20} />
          </div>
          <div className="repo-title">
            <div className="repo-breadcrumb">
              <button type="button" onClick={onBack}>
                Проекты
              </button>
              <span>/</span>
              <h1>{project.name}</h1>
              <span className="visibility">#{project.id}</span>
            </div>
            <p className="repo-url-line">
              <span className="mono">{project.repoUrl}</span>
              <button
                type="button"
                className="inline-link"
                onClick={() => void openExternalUrl(project.repoUrl)}
              >
                <ExternalLink size={12} /> Открыть на GitHub
              </button>
            </p>
          </div>
        </div>
        <div className="repo-actions">
          <button type="button" className="gh-button" onClick={onBack}>
            <ArrowLeft size={14} /> Все проекты
          </button>
          <button
            type="button"
            className="gh-button"
            onClick={() => void handleSync()}
            disabled={syncing}
          >
            <RefreshCw size={14} className={syncing ? "spin" : ""} /> Синхронизировать
          </button>
          <button type="button" className="gh-button" onClick={() => setShowEditModal(true)}>
            <Pencil size={14} /> Редактировать
          </button>
          <button
            type="button"
            className="gh-button danger"
            onClick={() => setShowDeleteModal(true)}
          >
            <Trash2 size={14} /> Удалить
          </button>
          <button
            type="button"
            className="gh-button primary"
            onClick={() => setShowEnqueueModal(true)}
          >
            <Zap size={14} /> Запустить анализ
          </button>
        </div>
      </div>

      {syncSummary && (
        <div className="sync-summary-banner">
          <b>Результат синхронизации GitHub:</b>
          <span>Добавлено: <b>{syncSummary.added}</b></span>
          <span>Пропущено: <b>{syncSummary.skipped}</b></span>
          <span>Актуально: <b>{syncSummary.alreadyCurrent ? "Да" : "Нет"}</b></span>
          {syncSummary.historyClassification && (
            <span>
              Классификация: <code className="mono">{syncSummary.historyClassification}</code>
            </span>
          )}
          <button
            type="button"
            className="header-icon"
            style={{ marginLeft: "auto" }}
            onClick={() => setSyncSummary(null)}
            aria-label="Скрыть сводку"
          >
            <X size={14} />
          </button>
        </div>
      )}

      <nav className="repo-tabs">
        {([
          { id: "analyses", label: "Анализы", icon: Activity },
          { id: "commits", label: "Коммиты", icon: GitCommitHorizontal },
          { id: "rules", label: "Правила", icon: ShieldCheck }
        ] as const).map((t) => {
          const Icon = t.icon;
          return (
            <button
              type="button"
              key={t.id}
              className={projectTab === t.id ? "active" : ""}
              onClick={() => onTabChange(t.id)}
            >
              <Icon size={16} />
              {t.label}
            </button>
          );
        })}
      </nav>

      <div className="repo-content">
        {projectTab === "commits" && (
          <ProjectCommitsTab
            project={project}
            refreshKey={commitsRefreshKey}
            onToast={onToast}
          />
        )}
        {projectTab === "analyses" && (
          <ProjectAnalysesTab
            project={project}
            refreshKey={analysesRefreshKey}
            preferredAnalysisId={preferredAnalysisId}
            onClearPreferred={() => setPreferredAnalysisId(null)}
            onOpenEnqueue={() => setShowEnqueueModal(true)}
            onToast={onToast}
          />
        )}
        {projectTab === "rules" && (
          <ProjectRulesTab project={project} onToast={onToast} />
        )}
      </div>

      {showEditModal && (
        <EditProjectModal
          project={project}
          onClose={() => setShowEditModal(false)}
          onSaved={(updated) => {
            setProject(updated);
            setShowEditModal(false);
            onProjectUpdated(updated);
          }}
        />
      )}

      {showDeleteModal && (
        <DeleteProjectModal
          project={project}
          onClose={() => setShowDeleteModal(false)}
          onDeleted={() => {
            setShowDeleteModal(false);
            onProjectDeleted(project.id);
          }}
        />
      )}

      {showEnqueueModal && (
        <EnqueueAnalysisModal
          project={project}
          onClose={() => setShowEnqueueModal(false)}
          onEnqueued={(analysis) => {
            setShowEnqueueModal(false);
            setPreferredAnalysisId(analysis.id);
            setAnalysesRefreshKey((k) => k + 1);
            onTabChange("analyses");
            onToast(`Анализ #${analysis.id} поставлен в очередь.`);
          }}
        />
      )}
    </>
  );
}

function ProjectCommitsTab({
  project,
  refreshKey,
  onToast
}: {
  project: ProjectDto;
  refreshKey: number;
  onToast: (message: string) => void;
}) {
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<PagedResultDto<CommitDto> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [showAddCommit, setShowAddCommit] = useState(false);

  const loadCommits = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const data = await listCommits(String(project.id), {
        page,
        pageSize: COMMITS_PAGE_SIZE
      });
      setResult(data);
    } catch (err) {
      setError(formatApiError(err));
    } finally {
      setLoading(false);
    }
  }, [project.id, page]);

  useEffect(() => {
    void loadCommits();
  }, [loadCommits, refreshKey]);

  const items = result?.items ?? [];
  const totalCount = result?.totalCount ?? 0;
  const pageSize = result?.pageSize ?? COMMITS_PAGE_SIZE;
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));

  return (
    <section className="repo-panel">
      <div className="repo-panel-heading">
        <div>
          <h2>История коммитов</h2>
          <p>Зарегистрированные и синхронизированные коммиты проекта {project.name}</p>
        </div>
        <div className="welcome-actions">
          <button
            type="button"
            className="gh-button"
            onClick={() => void loadCommits()}
            disabled={loading}
          >
            <RefreshCw size={14} className={loading ? "spin" : ""} /> Обновить
          </button>
          <button
            type="button"
            className="gh-button primary"
            onClick={() => setShowAddCommit(true)}
          >
            <Plus size={14} /> Зарегистрировать коммит
          </button>
        </div>
      </div>

      {error && (
        <div style={{ padding: 14 }}>
          <div className="alert-error" role="alert">
            <AlertCircle size={16} />
            <span>{error}</span>
          </div>
        </div>
      )}

      {loading && !result ? (
        <div className="loading-panel">
          <Loader2 size={18} className="spin" />
          <span>Загрузка коммитов…</span>
        </div>
      ) : (
        <>
          <div className="commit-list">
            {items.map((c) => (
              <div className="commit-list-row" key={c.id}>
                <div className="commit-graph">
                  <span />
                </div>
                <div className="commit-list-message">
                  <b>{c.message || "Без сообщения"}</b>
                  <small>{formatDateTime(c.commitDate)}</small>
                </div>
                <code className="commit-hash">{shortCommitHash(c.commitHash)}</code>
                <button
                  type="button"
                  className="gh-button compact"
                  onClick={() => void openExternalUrl(c.gitHubUrl)}
                >
                  <ExternalLink size={12} /> GitHub
                </button>
              </div>
            ))}
            {items.length === 0 && (
              <div className="empty-state">
                Коммитов пока нет. Нажмите «Синхронизировать» или зарегистрируйте коммит по URL.
              </div>
            )}
          </div>

          <div className="pagination-bar">
            <span className="pagination-info">
              Всего: <b>{totalCount}</b> · Страница <b>{page}</b> из <b>{totalPages}</b>
            </span>
            <div className="pagination-actions">
              <button
                type="button"
                className="gh-button compact"
                disabled={page <= 1 || loading}
                onClick={() => setPage((p) => Math.max(1, p - 1))}
              >
                <ChevronLeft size={13} /> Назад
              </button>
              <button
                type="button"
                className="gh-button compact"
                disabled={page >= totalPages || loading}
                onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
              >
                Вперёд <ChevronRight size={13} />
              </button>
            </div>
          </div>
        </>
      )}

      {showAddCommit && (
        <AddCommitModal
          projectId={project.id}
          onClose={() => setShowAddCommit(false)}
          onCreated={(created) => {
            setShowAddCommit(false);
            setPage(1);
            void loadCommits();
            onToast(`Коммит ${shortCommitHash(created.commitHash)} зарегистрирован.`);
          }}
        />
      )}
    </section>
  );
}

function EditProjectModal({
  project,
  onClose,
  onSaved
}: {
  project: ProjectDto;
  onClose: () => void;
  onSaved: (project: ProjectDto) => void;
}) {
  const [name, setName] = useState(project.name);
  const [repoUrl, setRepoUrl] = useState(project.repoUrl);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);

    const trimmedName = name.trim();
    const trimmedUrl = repoUrl.trim();

    if (trimmedName.length < 3 || trimmedName.length > 50) {
      setError("Название проекта должно содержать от 3 до 50 символов.");
      return;
    }

    if (!isValidGitHubRepoUrl(trimmedUrl)) {
      setError("Укажите корректный URL репозитория в формате https://github.com/owner/repository.");
      return;
    }

    setSubmitting(true);
    try {
      const updated = await updateProject(String(project.id), {
        name: trimmedName,
        repoUrl: trimmedUrl
      });
      onSaved(updated);
    } catch (err) {
      setError(formatApiError(err));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="modal-backdrop" onMouseDown={() => !submitting && onClose()}>
      <div className="modal" onMouseDown={(e) => e.stopPropagation()}>
        <div className="modal-head">
          <div>
            <span className="eyebrow">ПРОЕКТ #{project.id}</span>
            <h2>Редактировать проект</h2>
          </div>
          <button
            type="button"
            className="header-icon"
            onClick={onClose}
            disabled={submitting}
            aria-label="Закрыть"
          >
            <X size={18} />
          </button>
        </div>

        <form onSubmit={(e) => void handleSubmit(e)} className="modal-form">
          {error && (
            <div className="alert-error" role="alert">
              <AlertCircle size={16} />
              <span>{error}</span>
            </div>
          )}

          <label>
            Название проекта (3–50 символов)
            <input
              className="field"
              value={name}
              onChange={(e) => setName(e.target.value)}
              disabled={submitting}
              autoFocus
            />
          </label>

          <label>
            GitHub repository URL
            <input
              className="field mono"
              value={repoUrl}
              onChange={(e) => setRepoUrl(e.target.value)}
              disabled={submitting}
            />
          </label>

          <div className="modal-actions">
            <button type="button" className="gh-button" onClick={onClose} disabled={submitting}>
              Отмена
            </button>
            <button type="submit" className="gh-button primary" disabled={submitting}>
              {submitting && <Loader2 size={13} className="spin" />}
              Сохранить
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}

function DeleteProjectModal({
  project,
  onClose,
  onDeleted
}: {
  project: ProjectDto;
  onClose: () => void;
  onDeleted: () => void;
}) {
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const handleConfirm = async () => {
    setSubmitting(true);
    setError(null);
    try {
      await deleteProject(String(project.id));
      onDeleted();
    } catch (err) {
      setError(formatApiError(err));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="modal-backdrop" onMouseDown={() => !submitting && onClose()}>
      <div className="modal" onMouseDown={(e) => e.stopPropagation()}>
        <div className="modal-head">
          <div>
            <span className="eyebrow">УДАЛЕНИЕ ПРОЕКТА</span>
            <h2>Удалить «{project.name}»?</h2>
          </div>
          <button
            type="button"
            className="header-icon"
            onClick={onClose}
            disabled={submitting}
            aria-label="Закрыть"
          >
            <X size={18} />
          </button>
        </div>

        <p className="helper" style={{ fontSize: 12 }}>
          Проект <b>{project.name}</b> и связанные с ним коммиты, анализы и настройки правил будут
          удалены без возможности восстановления.
        </p>

        {error && (
          <div className="alert-error" role="alert" style={{ marginTop: 12 }}>
            <AlertCircle size={16} />
            <span>{error}</span>
          </div>
        )}

        <div className="modal-actions">
          <button type="button" className="gh-button" onClick={onClose} disabled={submitting}>
            Отмена
          </button>
          <button
            type="button"
            className="gh-button danger-solid"
            onClick={() => void handleConfirm()}
            disabled={submitting}
          >
            {submitting && <Loader2 size={13} className="spin" />}
            Удалить проект
          </button>
        </div>
      </div>
    </div>
  );
}

function AddCommitModal({
  projectId,
  onClose,
  onCreated
}: {
  projectId: number;
  onClose: () => void;
  onCreated: (commit: CommitDto) => void;
}) {
  const [commitUrl, setCommitUrl] = useState("");
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);

    const trimmed = commitUrl.trim();
    if (!trimmed) {
      setError("Укажите URL коммита на GitHub.");
      return;
    }

    setSubmitting(true);
    try {
      const created = await createCommit(String(projectId), { commitUrl: trimmed });
      onCreated(created);
    } catch (err) {
      setError(formatApiError(err));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="modal-backdrop" onMouseDown={() => !submitting && onClose()}>
      <div className="modal" onMouseDown={(e) => e.stopPropagation()}>
        <div className="modal-head">
          <div>
            <span className="eyebrow">КОММИТ</span>
            <h2>Зарегистрировать коммит</h2>
          </div>
          <button
            type="button"
            className="header-icon"
            onClick={onClose}
            disabled={submitting}
            aria-label="Закрыть"
          >
            <X size={18} />
          </button>
        </div>

        <form onSubmit={(e) => void handleSubmit(e)} className="modal-form">
          {error && (
            <div className="alert-error" role="alert">
              <AlertCircle size={16} />
              <span>{error}</span>
            </div>
          )}

          <label>
            URL коммита на GitHub
            <input
              className="field mono"
              value={commitUrl}
              onChange={(e) => setCommitUrl(e.target.value)}
              placeholder="https://github.com/owner/repo/commit/<sha>"
              disabled={submitting}
              autoFocus
            />
          </label>

          <p className="helper">
            Backend проверит принадлежность коммита репозиторию проекта и загрузит метаданные.
          </p>

          <div className="modal-actions">
            <button type="button" className="gh-button" onClick={onClose} disabled={submitting}>
              Отмена
            </button>
            <button type="submit" className="gh-button primary" disabled={submitting}>
              {submitting && <Loader2 size={13} className="spin" />}
              Зарегистрировать
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}

function ProjectAnalysesTab({
  project,
  refreshKey,
  preferredAnalysisId,
  onClearPreferred,
  onOpenEnqueue,
  onToast
}: {
  project: ProjectDto;
  refreshKey: number;
  preferredAnalysisId: number | null;
  onClearPreferred: () => void;
  onOpenEnqueue: () => void;
  onToast: (message: string) => void;
}) {
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<PagedResultDto<AnalysisSummaryDto> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [selectedAnalysisId, setSelectedAnalysisId] = useState<number | null>(null);
  const [selectedDetails, setSelectedDetails] = useState<AnalysisDto | null>(null);
  const [resultsRefreshKey, setResultsRefreshKey] = useState(0);
  const [drawerFinding, setDrawerFinding] = useState<AnalysisResultDto | null>(null);
  const [deleteTarget, setDeleteTarget] = useState<AnalysisSummaryDto | null>(null);
  const [confirmClearFailed, setConfirmClearFailed] = useState(false);
  const [deleting, setDeleting] = useState(false);
  const [deleteError, setDeleteError] = useState<string | null>(null);

  const [compareBuilderOpen, setCompareBuilderOpen] = useState(false);
  const [comparison, setComparison] = useState<AnalysisComparisonDto | null>(null);
  const [comparing, setComparing] = useState(false);
  const [compareError, setCompareError] = useState<string | null>(null);
  const [compareMode, setCompareMode] = useState<"analyses" | "commits">("analyses");
  const [compareBaseId, setCompareBaseId] = useState("");
  const [compareTargetId, setCompareTargetId] = useState("");
  const [compareBaseCommit, setCompareBaseCommit] = useState("");
  const [compareTargetCommit, setCompareTargetCommit] = useState("");
  const [compareCommits, setCompareCommits] = useState<CommitDto[] | null>(null);
  const [loadingCompareCommits, setLoadingCompareCommits] = useState(false);
  const [compareCommitsError, setCompareCommitsError] = useState<string | null>(null);
  const [promptFindings, setPromptFindings] = useState<AnalysisResultDto[] | null>(null);

  const pollingRef = useRef(false);
  const previousStatusRef = useRef<Map<number, string>>(new Map());

  const loadAnalyses = useCallback(
    async (silent = false) => {
      if (!silent) {
        setLoading(true);
        setError(null);
      }
      try {
        const data = await listProjectAnalyses(String(project.id), {
          page,
          pageSize: ANALYSES_PAGE_SIZE
        });

        let transitionedToTerminal = false;
        const prevMap = previousStatusRef.current;
        for (const item of data.items) {
          const prev = prevMap.get(item.id);
          if (
            (prev === "Pending" || prev === "Running") &&
            (item.status === "Completed" || item.status === "Failed")
          ) {
            transitionedToTerminal = true;
          }
          prevMap.set(item.id, item.status);
        }

        setResult(data);
        if (transitionedToTerminal) {
          setResultsRefreshKey((k) => k + 1);
        }
      } catch (err) {
        if (!silent) {
          setError(formatApiError(err));
        }
      } finally {
        if (!silent) {
          setLoading(false);
        }
      }
    },
    [project.id, page]
  );

  useEffect(() => {
    void loadAnalyses(false);
  }, [loadAnalyses, refreshKey]);

  const items = result?.items ?? [];
  const totalCount = result?.totalCount ?? 0;
  const pageSize = result?.pageSize ?? ANALYSES_PAGE_SIZE;
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));
  const completedAnalyses = items.filter((a) => a.status === "Completed");
  const completedCommitIds = new Set(completedAnalyses.map((a) => a.commitId));

  useEffect(() => {
    if (completedAnalyses.length >= 2 && !compareBaseId && !compareTargetId) {
      setCompareTargetId(String(completedAnalyses[0].id));
      setCompareBaseId(String(completedAnalyses[1].id));
    }
  }, [completedAnalyses, compareBaseId, compareTargetId]);

  useEffect(() => {
    if (!compareBuilderOpen || compareCommits !== null || loadingCompareCommits) {
      return;
    }

    let cancelled = false;
    setLoadingCompareCommits(true);
    setCompareCommitsError(null);

    void listCommits(String(project.id), { page: 1, pageSize: 100 })
      .then((res) => {
        if (cancelled) return;
        const list = res.items ?? [];
        setCompareCommits(list);

        if (!compareBaseCommit && !compareTargetCommit && list.length >= 2) {
          const withAnalysis = list.filter((c) => completedCommitIds.has(c.id));
          const source = withAnalysis.length >= 2 ? withAnalysis : list;
          setCompareTargetCommit(source[0].commitHash);
          setCompareBaseCommit(source[1].commitHash);
        }
      })
      .catch((err) => {
        if (!cancelled) {
          setCompareCommitsError(formatApiError(err));
        }
      })
      .finally(() => {
        if (!cancelled) {
          setLoadingCompareCommits(false);
        }
      });

    return () => {
      cancelled = true;
    };
  }, [
    compareBuilderOpen,
    compareCommits,
    loadingCompareCommits,
    project.id,
    compareBaseCommit,
    compareTargetCommit,
    completedCommitIds
  ]);

  useEffect(() => {
    if (preferredAnalysisId !== null) {
      setPage(1);
      setSelectedAnalysisId(preferredAnalysisId);
      onClearPreferred();
      return;
    }

    if (items.length === 0) {
      setSelectedAnalysisId(null);
      return;
    }

    if (selectedAnalysisId === null || !items.some((a) => a.id === selectedAnalysisId)) {
      setSelectedAnalysisId(items[0].id);
    }
  }, [items, preferredAnalysisId, selectedAnalysisId, onClearPreferred]);

  const selectedSummary = items.find((a) => a.id === selectedAnalysisId) ?? null;

  useEffect(() => {
    if (selectedAnalysisId === null) {
      setSelectedDetails(null);
      return;
    }

    let cancelled = false;
    void (async () => {
      try {
        const detail = await getProjectAnalysisById(String(project.id), selectedAnalysisId);
        if (!cancelled) {
          setSelectedDetails(detail);
        }
      } catch {
        if (!cancelled) {
          setSelectedDetails(null);
        }
      }
    })();

    return () => {
      cancelled = true;
    };
  }, [project.id, selectedAnalysisId, resultsRefreshKey, refreshKey]);

  const hasActive = items.some((a) => a.status === "Pending" || a.status === "Running");

  useEffect(() => {
    if (!hasActive) {
      return;
    }

    const timer = window.setInterval(async () => {
      if (pollingRef.current) {
        return;
      }
      pollingRef.current = true;
      try {
        await loadAnalyses(true);
      } finally {
        pollingRef.current = false;
      }
    }, POLL_INTERVAL_MS);

    return () => window.clearInterval(timer);
  }, [hasActive, loadAnalyses]);

  const activeErrorMessage = selectedDetails?.errorMessage ?? selectedSummary?.errorMessage ?? null;
  const hasFailed = items.some((a) => a.status === "Failed");

  const handleConfirmDeleteSingle = async () => {
    if (!deleteTarget) {
      return;
    }
    setDeleting(true);
    setDeleteError(null);
    try {
      await deleteProjectAnalysis(String(project.id), deleteTarget.id);
      const removedId = deleteTarget.id;
      setDeleteTarget(null);
      if (selectedAnalysisId === removedId) {
        setSelectedAnalysisId(null);
        setSelectedDetails(null);
      }
      await loadAnalyses(false);
      onToast(`Анализ #${removedId} удалён`);
    } catch (err) {
      setDeleteError(formatApiError(err));
    } finally {
      setDeleting(false);
    }
  };

  const handleConfirmClearFailed = async () => {
    setDeleting(true);
    setDeleteError(null);
    try {
      const res = await deleteFailedProjectAnalyses(String(project.id));
      setConfirmClearFailed(false);
      if (selectedSummary?.status === "Failed") {
        setSelectedAnalysisId(null);
        setSelectedDetails(null);
      }
      await loadAnalyses(false);
      onToast(`Удалено ошибочных анализов: ${res.deletedCount}`);
    } catch (err) {
      setDeleteError(formatApiError(err));
    } finally {
      setDeleting(false);
    }
  };

  return (
    <>
      <section className="repo-panel">
        <div className="repo-panel-heading">
          <div>
            <h2>Анализы</h2>
            <p>
              Запуски статического анализа для {project.name}
              {hasActive && (
                <span className="polling-indicator">
                  <Loader2 size={12} className="spin" /> Обновление статусов…
                </span>
              )}
            </p>
          </div>
          <div className="welcome-actions">
            {hasFailed && (
              <button
                type="button"
                className="gh-button danger"
                onClick={() => {
                  setDeleteError(null);
                  setConfirmClearFailed(true);
                }}
                disabled={loading || deleting}
              >
                <Trash2 size={14} /> Очистить ошибочные
              </button>
            )}
            <button
              type="button"
              className="gh-button compact"
              onClick={() => setCompareBuilderOpen((open) => !open)}
              aria-expanded={compareBuilderOpen}
            >
              <GitCompareArrows size={13} /> Сравнить
            </button>
            <button
              type="button"
              className="gh-button"
              onClick={() => void loadAnalyses(false)}
              disabled={loading}
            >
              <RefreshCw size={14} className={loading ? "spin" : ""} /> Обновить
            </button>
            <button type="button" className="gh-button primary" onClick={onOpenEnqueue}>
              <Zap size={14} /> Запустить анализ
            </button>
          </div>
        </div>

        {error && (
          <div style={{ padding: 14 }}>
            <div className="alert-error" role="alert">
              <AlertCircle size={16} />
              <span>{error}</span>
            </div>
          </div>
        )}

        {loading && !result ? (
          <div className="loading-panel" style={{ border: 0, borderRadius: 0 }}>
            <Loader2 size={18} className="spin" />
            <span>Загрузка анализов…</span>
          </div>
        ) : (
          <>
            <div className="analysis-list">
              {items.map((a) => {
                const isActive = a.status === "Pending" || a.status === "Running";
                return (
                  <div
                    role="button"
                    tabIndex={0}
                    className={`analysis-list-row selectable ${selectedAnalysisId === a.id ? "selected" : ""}`}
                    key={a.id}
                    onClick={() => setSelectedAnalysisId(a.id)}
                    onKeyDown={(e) => {
                      if (e.key === "Enter" || e.key === " ") {
                        e.preventDefault();
                        setSelectedAnalysisId(a.id);
                      }
                    }}
                  >
                    <div className="analysis-id">#{a.id}</div>
                    <div className="analysis-list-main">
                      <b>
                        Коммит <code className="commit-hash">{shortCommitHash(a.commitHash)}</code>
                      </b>
                      <small>
                        Создан: {formatDateTime(a.createdAt)}
                        {a.completedAt ? ` · Завершён: ${formatDateTime(a.completedAt)}` : ""}
                      </small>
                      {a.status === "Failed" && a.errorMessage && (
                        <small className="analysis-row-error">{a.errorMessage}</small>
                      )}
                    </div>
                    <div className="analysis-status-cell">
                      <StatusBadge value={a.status} />
                      {a.status === "Completed" && (
                        <button
                          type="button"
                          className="gh-button compact"
                          title="Сравнить с предыдущим завершённым анализом"
                          aria-label={`Сравнить анализ #${a.id} с предыдущим`}
                          disabled={comparing}
                          onClick={async (e) => {
                            e.stopPropagation();
                            setComparing(true);
                            setCompareError(null);
                            try {
                              const dto = await compareProjectAnalyses(String(project.id), {
                                targetAnalysisId: a.id
                              });
                              setComparison(dto);
                              setSelectedAnalysisId(a.id);
                            } catch (err) {
                              setCompareError(formatApiError(err));
                            } finally {
                              setComparing(false);
                            }
                          }}
                        >
                          <GitCompareArrows size={12} /> Сравнить с пред.
                        </button>
                      )}
                      <button
                        type="button"
                        className="header-icon danger-icon"
                        title={isActive ? "Нельзя удалить активный анализ" : "Удалить анализ"}
                        aria-label={`Удалить анализ #${a.id}`}
                        disabled={isActive || deleting}
                        onClick={(e) => {
                          e.stopPropagation();
                          setDeleteError(null);
                          setDeleteTarget(a);
                        }}
                      >
                        <Trash2 size={14} />
                      </button>
                    </div>
                  </div>
                );
              })}
              {items.length === 0 && (
                <div className="empty-state">
                  Для этого проекта ещё не запускались анализы. Нажмите «Запустить анализ».
                </div>
              )}
            </div>

            <div className="pagination-bar">
              <span className="pagination-info">
                Всего: <b>{totalCount}</b> · Страница <b>{page}</b> из <b>{totalPages}</b>
              </span>
              <div className="pagination-actions">
                <button
                  type="button"
                  className="gh-button compact"
                  disabled={page <= 1 || loading}
                  onClick={() => setPage((p) => Math.max(1, p - 1))}
                >
                  <ChevronLeft size={13} /> Назад
                </button>
                <button
                  type="button"
                  className="gh-button compact"
                  disabled={page >= totalPages || loading}
                  onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
                >
                  Вперёд <ChevronRight size={13} />
                </button>
              </div>
            </div>
          </>
        )}
      </section>

      {compareError && !compareBuilderOpen && (
        <div className="alert-error" role="alert" style={{ marginTop: 12 }}>
          <AlertCircle size={16} />
          <span>{compareError}</span>
        </div>
      )}

      {compareBuilderOpen && (
        <section className="standard-panel compare-builder-panel" aria-label="Выбор пары для сравнения">
          <div className="compare-builder-head">
            <span className="compare-builder-title">Сравнение отчётов анализа</span>
            <div className="compare-segmented" role="group" aria-label="Режим выбора">
              <button
                type="button"
                className={`compare-seg-btn ${compareMode === "analyses" ? "active" : ""}`}
                onClick={() => {
                  setCompareMode("analyses");
                  setCompareError(null);
                }}
              >
                По анализам
              </button>
              <button
                type="button"
                className={`compare-seg-btn ${compareMode === "commits" ? "active" : ""}`}
                onClick={() => {
                  setCompareMode("commits");
                  setCompareError(null);
                }}
              >
                По коммитам
              </button>
            </div>
          </div>

          {compareMode === "analyses" ? (
            completedAnalyses.length < 2 ? (
              <div className="compare-builder-hint">
                Для сравнения нужно минимум 2 завершённых (Completed) анализа в проекте.
              </div>
            ) : (
              <div className="compare-builder-grid">
                <div className="compare-field">
                  <label htmlFor="compare-base-analysis">Базовый (было)</label>
                  <select
                    id="compare-base-analysis"
                    className="select-field"
                    value={compareBaseId}
                    onChange={(e) => setCompareBaseId(e.target.value)}
                  >
                    <option value="">Выберите анализ…</option>
                    {completedAnalyses.map((a) => (
                      <option key={`base-${a.id}`} value={String(a.id)}>
                        #{a.id} · {shortCommitHash(a.commitHash)} · {formatDateTime(a.completedAt ?? a.createdAt)}
                      </option>
                    ))}
                  </select>
                </div>

                <button
                  type="button"
                  className="header-icon compare-swap-btn"
                  title="Поменять местами"
                  aria-label="Поменять базовый и целевой анализы местами"
                  onClick={() => {
                    setCompareBaseId(compareTargetId);
                    setCompareTargetId(compareBaseId);
                  }}
                >
                  <ArrowLeftRight size={14} />
                </button>

                <div className="compare-field">
                  <label htmlFor="compare-target-analysis">Целевой (стало)</label>
                  <select
                    id="compare-target-analysis"
                    className="select-field"
                    value={compareTargetId}
                    onChange={(e) => setCompareTargetId(e.target.value)}
                  >
                    <option value="">Выберите анализ…</option>
                    {completedAnalyses.map((a) => (
                      <option key={`target-${a.id}`} value={String(a.id)}>
                        #{a.id} · {shortCommitHash(a.commitHash)} · {formatDateTime(a.completedAt ?? a.createdAt)}
                      </option>
                    ))}
                  </select>
                </div>

                <button
                  type="button"
                  className="gh-button primary"
                  disabled={
                    comparing ||
                    !compareBaseId ||
                    !compareTargetId ||
                    compareBaseId === compareTargetId
                  }
                  onClick={async () => {
                    setComparing(true);
                    setCompareError(null);
                    try {
                      const dto = await compareProjectAnalyses(String(project.id), {
                        baseAnalysisId: Number(compareBaseId),
                        targetAnalysisId: Number(compareTargetId)
                      });
                      setComparison(dto);
                    } catch (err) {
                      setCompareError(formatApiError(err));
                    } finally {
                      setComparing(false);
                    }
                  }}
                >
                  {comparing ? <Loader2 size={13} className="spin" /> : <GitCompareArrows size={13} />}
                  Сравнить
                </button>
              </div>
            )
          ) : loadingCompareCommits ? (
            <div className="compare-builder-hint">
              <Loader2 size={14} className="spin" /> Загрузка коммитов проекта…
            </div>
          ) : compareCommitsError ? (
            <div className="alert-error" role="alert">
              <AlertCircle size={16} />
              <span>{compareCommitsError}</span>
            </div>
          ) : !compareCommits || compareCommits.length < 2 ? (
            <div className="compare-builder-hint">
              Для сравнения по коммитам в проекте должно быть минимум 2 коммита.
            </div>
          ) : (
            <div className="compare-builder-grid">
              <div className="compare-field">
                <label htmlFor="compare-base-commit">Базовый коммит (было)</label>
                <select
                  id="compare-base-commit"
                  className="select-field"
                  value={compareBaseCommit}
                  onChange={(e) => setCompareBaseCommit(e.target.value)}
                >
                  <option value="">Выберите коммит…</option>
                  {compareCommits.map((c) => {
                    const msg = (c.message ?? "").trim();
                    const shortMsg = msg.length > 48 ? `${msg.slice(0, 48)}…` : msg || "без сообщения";
                    const hasAnalysis = completedCommitIds.has(c.id) ? " · ✓ есть анализ" : "";
                    return (
                      <option key={`base-c-${c.id}`} value={c.commitHash}>
                        {shortCommitHash(c.commitHash)} · {shortMsg} · {formatDateTime(c.commitDate)}
                        {hasAnalysis}
                      </option>
                    );
                  })}
                </select>
              </div>

              <button
                type="button"
                className="header-icon compare-swap-btn"
                title="Поменять местами"
                aria-label="Поменять базовый и целевой коммиты местами"
                onClick={() => {
                  setCompareBaseCommit(compareTargetCommit);
                  setCompareTargetCommit(compareBaseCommit);
                }}
              >
                <ArrowLeftRight size={14} />
              </button>

              <div className="compare-field">
                <label htmlFor="compare-target-commit">Целевой коммит (стало)</label>
                <select
                  id="compare-target-commit"
                  className="select-field"
                  value={compareTargetCommit}
                  onChange={(e) => setCompareTargetCommit(e.target.value)}
                >
                  <option value="">Выберите коммит…</option>
                  {compareCommits.map((c) => {
                    const msg = (c.message ?? "").trim();
                    const shortMsg = msg.length > 48 ? `${msg.slice(0, 48)}…` : msg || "без сообщения";
                    const hasAnalysis = completedCommitIds.has(c.id) ? " · ✓ есть анализ" : "";
                    return (
                      <option key={`target-c-${c.id}`} value={c.commitHash}>
                        {shortCommitHash(c.commitHash)} · {shortMsg} · {formatDateTime(c.commitDate)}
                        {hasAnalysis}
                      </option>
                    );
                  })}
                </select>
              </div>

              <button
                type="button"
                className="gh-button primary"
                disabled={
                  comparing ||
                  !compareBaseCommit ||
                  !compareTargetCommit ||
                  compareBaseCommit === compareTargetCommit
                }
                onClick={async () => {
                  setComparing(true);
                  setCompareError(null);
                  try {
                    const dto = await compareProjectAnalyses(String(project.id), {
                      baseCommit: compareBaseCommit,
                      targetCommit: compareTargetCommit
                    });
                    setComparison(dto);
                  } catch (err) {
                    setCompareError(formatApiError(err));
                  } finally {
                    setComparing(false);
                  }
                }}
              >
                {comparing ? <Loader2 size={13} className="spin" /> : <GitCompareArrows size={13} />}
                Сравнить
              </button>
            </div>
          )}

          {compareError && (
            <div className="alert-error" role="alert" style={{ marginTop: 10 }}>
              <AlertCircle size={16} />
              <span>{compareError}</span>
            </div>
          )}
        </section>
      )}

      {comparison && (
        <AnalysisComparisonPanel
          comparison={comparison}
          onSelectFinding={(finding) => setDrawerFinding(finding)}
          onOpenPromptBuilder={(findings) => setPromptFindings(findings)}
          onClose={() => setComparison(null)}
        />
      )}

      {promptFindings && comparison && (
        <PromptBuilderModal
          analysisId={comparison.targetAnalysis.id}
          projectName={project.name}
          commitHash={comparison.targetAnalysis.commitHash}
          initialFindings={promptFindings}
          onClose={() => setPromptFindings(null)}
          onToast={onToast}
        />
      )}

      {selectedSummary && (
        <section className="repo-panel selected-analysis">
          <div className="repo-panel-heading">
            <div>
              <h2>
                Замечания анализа #{selectedSummary.id} ·{" "}
                <code className="commit-hash">{shortCommitHash(selectedSummary.commitHash)}</code>
              </h2>
              <p>Серверная фильтрация, сортировка и постраничная выборка результатов</p>
            </div>
            <StatusBadge value={selectedSummary.status} />
          </div>

          {selectedSummary.status === "Failed" && activeErrorMessage && (
            <div style={{ padding: "12px 16px 0" }}>
              <div className="alert-error" role="alert">
                <AlertCircle size={16} />
                <span>{activeErrorMessage}</span>
              </div>
            </div>
          )}

          <AnalysisResultsPanel
            analysisId={selectedSummary.id}
            refreshKey={resultsRefreshKey}
            projectName={project.name}
            commitHash={selectedSummary.commitHash}
            analysisStatus={selectedSummary.status}
            createdAt={selectedSummary.createdAt}
            completedAt={selectedSummary.completedAt}
            onSelectFinding={(finding) => setDrawerFinding(finding)}
            onToast={onToast}
          />
        </section>
      )}

      {drawerFinding && selectedSummary && (
        <FindingDrawer
          finding={drawerFinding}
          projectId={project.id}
          projectName={project.name}
          repoUrl={project.repoUrl}
          commitId={selectedSummary.commitId}
          commitHash={selectedSummary.commitHash}
          onClose={() => setDrawerFinding(null)}
          onToast={onToast}
        />
      )}

      {deleteTarget && (
        <div className="modal-backdrop" onMouseDown={() => !deleting && setDeleteTarget(null)}>
          <div className="modal" onMouseDown={(e) => e.stopPropagation()}>
            <div className="modal-head">
              <div>
                <span className="eyebrow">УДАЛЕНИЕ АНАЛИЗА</span>
                <h2>Удалить анализ #{deleteTarget.id}?</h2>
              </div>
              <button
                type="button"
                className="header-icon"
                onClick={() => setDeleteTarget(null)}
                disabled={deleting}
                aria-label="Закрыть"
              >
                <X size={18} />
              </button>
            </div>

            <p className="helper" style={{ fontSize: 12 }}>
              Будет удалён анализ <b>#{deleteTarget.id}</b> для коммита{" "}
              <code className="commit-hash">{shortCommitHash(deleteTarget.commitHash)}</code> (статус:{" "}
              <b>{deleteTarget.status}</b>) и все его замечания.
            </p>

            {deleteError && (
              <div className="alert-error" role="alert" style={{ marginTop: 12 }}>
                <AlertCircle size={16} />
                <span>{deleteError}</span>
              </div>
            )}

            <div className="modal-actions">
              <button
                type="button"
                className="gh-button"
                onClick={() => setDeleteTarget(null)}
                disabled={deleting}
              >
                Отмена
              </button>
              <button
                type="button"
                className="gh-button danger-solid"
                onClick={() => void handleConfirmDeleteSingle()}
                disabled={deleting}
              >
                {deleting && <Loader2 size={13} className="spin" />}
                Удалить анализ
              </button>
            </div>
          </div>
        </div>
      )}

      {confirmClearFailed && (
        <div className="modal-backdrop" onMouseDown={() => !deleting && setConfirmClearFailed(false)}>
          <div className="modal" onMouseDown={(e) => e.stopPropagation()}>
            <div className="modal-head">
              <div>
                <span className="eyebrow">ОЧИСТКА ОШИБОЧНЫХ АНАЛИЗОВ</span>
                <h2>Удалить все ошибочные анализы?</h2>
              </div>
              <button
                type="button"
                className="header-icon"
                onClick={() => setConfirmClearFailed(false)}
                disabled={deleting}
                aria-label="Закрыть"
              >
                <X size={18} />
              </button>
            </div>

            <p className="helper" style={{ fontSize: 12 }}>
              Все анализы проекта <b>{project.name}</b> со статусом <b>Failed</b> будут удалены без
              возможности восстановления. Завершённые и выполняющиеся анализы не будут затронуты.
            </p>

            {deleteError && (
              <div className="alert-error" role="alert" style={{ marginTop: 12 }}>
                <AlertCircle size={16} />
                <span>{deleteError}</span>
              </div>
            )}

            <div className="modal-actions">
              <button
                type="button"
                className="gh-button"
                onClick={() => setConfirmClearFailed(false)}
                disabled={deleting}
              >
                Отмена
              </button>
              <button
                type="button"
                className="gh-button danger-solid"
                onClick={() => void handleConfirmClearFailed()}
                disabled={deleting}
              >
                {deleting && <Loader2 size={13} className="spin" />}
                Очистить ошибочные
              </button>
            </div>
          </div>
        </div>
      )}
    </>
  );
}

function EnqueueAnalysisModal({
  project,
  onClose,
  onEnqueued
}: {
  project: ProjectDto;
  onClose: () => void;
  onEnqueued: (analysis: AnalysisDto) => void;
}) {
  const [commitSelector, setCommitSelector] = useState("");
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);

    const trimmed = commitSelector.trim();
    const dto: CreateProjectAnalysisDto = {};

    if (trimmed) {
      if (/^[1-9]\d*$/.test(trimmed)) {
        dto.commitId = Number(trimmed);
      } else if (/^[0-9a-fA-F]{7,64}$/.test(trimmed)) {
        dto.commitHash = trimmed;
      } else {
        setError("Укажите положительный ID коммита или Git-хэш (7–64 hex-символа), либо оставьте поле пустым.");
        return;
      }
    }

    setSubmitting(true);
    try {
      const analysis = await enqueueProjectAnalysis(String(project.id), dto);
      onEnqueued(analysis);
    } catch (err) {
      setError(formatApiError(err));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="modal-backdrop" onMouseDown={() => !submitting && onClose()}>
      <div className="modal" onMouseDown={(e) => e.stopPropagation()}>
        <div className="modal-head">
          <div>
            <span className="eyebrow">ЗАПУСК АНАЛИЗА</span>
            <h2>Анализ проекта «{project.name}»</h2>
          </div>
          <button
            type="button"
            className="header-icon"
            onClick={onClose}
            disabled={submitting}
            aria-label="Закрыть"
          >
            <X size={18} />
          </button>
        </div>

        <form onSubmit={(e) => void handleSubmit(e)} className="modal-form">
          {error && (
            <div className="alert-error" role="alert">
              <AlertCircle size={16} />
              <span>{error}</span>
            </div>
          )}

          <label>
            ID или хэш коммита (необязательно)
            <input
              className="field mono"
              value={commitSelector}
              onChange={(e) => setCommitSelector(e.target.value)}
              placeholder="Оставьте пустым для последнего коммита"
              disabled={submitting}
              autoFocus
            />
          </label>

          <p className="helper">
            Если поле пустое, Backend поставит в очередь анализ последнего зарегистрированного коммита проекта.
          </p>

          <div className="modal-actions">
            <button type="button" className="gh-button" onClick={onClose} disabled={submitting}>
              Отмена
            </button>
            <button type="submit" className="gh-button primary" disabled={submitting}>
              {submitting ? <Loader2 size={13} className="spin" /> : <Zap size={13} />}
              Запустить
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}

function ProjectRulesTab({
  project,
  onToast
}: {
  project: ProjectDto;
  onToast: (message: string) => void;
}) {
  const [rules, setRules] = useState<ProjectRuleDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [togglingRuleId, setTogglingRuleId] = useState<number | null>(null);
  const [configuringRule, setConfiguringRule] = useState<ProjectRuleDto | null>(null);

  const loadRules = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const data = await listProjectRules(String(project.id));
      setRules(data);
    } catch (err) {
      setError(formatApiError(err));
    } finally {
      setLoading(false);
    }
  }, [project.id]);

  useEffect(() => {
    void loadRules();
  }, [loadRules]);

  const handleToggle = async (rule: ProjectRuleDto) => {
    if (togglingRuleId !== null) {
      return;
    }

    const previousEnabled = rule.isEnabled;
    const nextEnabled = !previousEnabled;

    setTogglingRuleId(rule.id);
    setRules((prev) =>
      prev.map((item) => (item.id === rule.id ? { ...item, isEnabled: nextEnabled } : item))
    );

    try {
      const updated = await updateProjectRule(String(project.id), rule.id, {
        isEnabled: nextEnabled
      });
      setRules((prev) => prev.map((item) => (item.id === rule.id ? updated : item)));
      onToast(
        `Правило ${updated.code} ${updated.isEnabled ? "включено" : "отключено"} для проекта «${project.name}».`
      );
    } catch (err) {
      setRules((prev) =>
        prev.map((item) => (item.id === rule.id ? { ...item, isEnabled: previousEnabled } : item))
      );
      onToast(formatApiError(err));
    } finally {
      setTogglingRuleId(null);
    }
  };

  const disabledCount = rules.filter((r) => !r.isEnabled).length;

  return (
    <section className="repo-panel">
      <div className="repo-panel-heading">
        <div>
          <h2>Правила проекта {project.name}</h2>
          <p>
            По умолчанию все правила включены. Отключение применяется только к этому проекту.
          </p>
        </div>
        <div className="welcome-actions">
          <span className="visibility">Отключено: {disabledCount}</span>
          <button
            type="button"
            className="gh-button"
            onClick={() => void loadRules()}
            disabled={loading}
          >
            <RefreshCw size={14} className={loading ? "spin" : ""} /> Обновить
          </button>
        </div>
      </div>

      {error && (
        <div style={{ padding: 14 }}>
          <div className="alert-error" role="alert">
            <AlertCircle size={16} />
            <span>{error}</span>
          </div>
        </div>
      )}

      {loading && rules.length === 0 ? (
        <div className="loading-panel" style={{ border: 0, borderRadius: 0 }}>
          <Loader2 size={18} className="spin" />
          <span>Загрузка правил…</span>
        </div>
      ) : (
        <>
          <div className="table-head rules-table-extended">
            <span>КОД</span>
            <span>НАЗВАНИЕ</span>
            <span>АНАЛИЗАТОР</span>
            <span>УРОВЕНЬ</span>
            <span>АКТИВНО</span>
          </div>
          {rules.map((r) => {
            const isBusy = togglingRuleId === r.id;
            const hasOverride = r.severityOverride !== null && r.severityOverride !== r.defaultSeverity;
            const hasCustomConfig = r.configuration !== null && Object.keys(r.configuration).length > 0;
            return (
              <div className="table-line rules-table-extended" key={r.id}>
                <code className="rule-code">{r.code}</code>
                <div className="rule-title-cell">
                  <div className="rule-name-row">
                    <b>{r.name}</b>
                    {!r.isActive && (
                      <span className="inactive-rule-badge" title="Правило глобально неактивно">
                        Неактивно глобально
                      </span>
                    )}
                    {hasCustomConfig && (
                      <span className="custom-rule-badge" title="Задана проектная конфигурация">
                        Настроено
                      </span>
                    )}
                  </div>
                  {r.description && <small className="rule-description">{r.description}</small>}
                </div>
                <span>{r.analyzerType}</span>
                <div className="rule-name-row">
                  <SeverityBadge value={r.effectiveSeverity} />
                  {hasOverride && (
                    <span className="inactive-rule-badge" title={`По умолчанию: ${r.defaultSeverity}`}>
                      переопр.
                    </span>
                  )}
                </div>
                <div className="rule-actions-cell">
                  <button
                    type="button"
                    className="gh-button compact"
                    onClick={() => setConfiguringRule(r)}
                  >
                    <Settings size={12} /> Настроить
                  </button>
                  <button
                    type="button"
                    className={`switch ${r.isEnabled ? "on" : ""}`}
                    disabled={isBusy}
                    onClick={() => void handleToggle(r)}
                    aria-label={`Переключить ${r.code} для ${project.name}`}
                    aria-pressed={r.isEnabled}
                  >
                    <i />
                  </button>
                </div>
              </div>
            );
          })}
          {rules.length === 0 && (
            <div className="empty-state">Список правил для этого проекта пуст.</div>
          )}
        </>
      )}

      {configuringRule && (
        <RuleConfigModal
          project={project}
          rule={configuringRule}
          onClose={() => setConfiguringRule(null)}
          onSaved={(updated) => {
            setRules((prev) => prev.map((item) => (item.id === updated.id ? updated : item)));
            setConfiguringRule(null);
            onToast(`Настройки правила ${updated.code} сохранены.`);
          }}
        />
      )}
    </section>
  );
}
