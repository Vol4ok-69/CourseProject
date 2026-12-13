import {
  Activity,
  AlertCircle,
  AlertTriangle,
  ArrowRight,
  ArrowUpRight,
  Check,
  ChevronRight,
  Clock3,
  FolderGit2,
  Github,
  Loader2,
  Plus,
  RefreshCw,
  ShieldCheck,
  ShieldOff,
  X
} from "lucide-react";
import { useCallback, useEffect, useState } from "react";
import { getOverview } from "../api/dashboardApi";
import { formatApiError } from "../api/errors";
import { StatusBadge } from "../components/StatusBadge";
import type { DashboardOverviewDto, UserDto } from "../types/api";
import type { Page } from "../types/ui";
import { extractRepoSlug, formatDateTime, shortCommitHash } from "../utils/format";

interface OverviewPageProps {
  user: UserDto;
  refreshKey: number;
  onOpenProject: (projectId: number) => void;
  onNavigate: (page: Page) => void;
  onNew: () => void;
}

export function OverviewPage({
  user,
  refreshKey,
  onOpenProject,
  onNavigate,
  onNew
}: OverviewPageProps) {
  const isAdmin = user.roleName === "Admin";
  const [showAll, setShowAll] = useState(false);
  const [overview, setOverview] = useState<DashboardOverviewDto | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const loadOverview = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const data = await getOverview({ all: isAdmin && showAll });
      setOverview(data);
    } catch (err) {
      setError(formatApiError(err));
    } finally {
      setLoading(false);
    }
  }, [isAdmin, showAll]);

  useEffect(() => {
    void loadOverview();
  }, [loadOverview, refreshKey]);

  const summary = overview?.summary;
  const recentProjects = overview?.recentProjects ?? [];
  const recentAnalyses = overview?.recentAnalyses ?? [];

  return (
    <>
      <div className="home-welcome">
        <div>
          <h1>Добро пожаловать, {user.username}</h1>
          <p>Ваше рабочее пространство анализов.</p>
        </div>
        <div className="welcome-actions">
          {isAdmin && (
            <div className="scope-toggle" role="group" aria-label="Область просмотра">
              <button
                type="button"
                className={`filter-pill ${!showAll ? "active" : ""}`}
                onClick={() => setShowAll(false)}
              >
                Только мои
              </button>
              <button
                type="button"
                className={`filter-pill ${showAll ? "active" : ""}`}
                onClick={() => setShowAll(true)}
              >
                Все
              </button>
            </div>
          )}
          <button
            type="button"
            className="gh-button"
            onClick={() => void loadOverview()}
            disabled={loading}
          >
            <RefreshCw size={14} className={loading ? "spin" : ""} /> Обновить
          </button>
          <button type="button" className="gh-button primary" onClick={onNew}>
            <Plus size={15} /> Создать проект
          </button>
        </div>
      </div>

      {error && (
        <div className="alert-error" role="alert" style={{ marginBottom: 16 }}>
          <AlertCircle size={16} />
          <span>{error}</span>
        </div>
      )}

      {loading && !overview ? (
        <div className="loading-panel">
          <Loader2 size={18} className="spin" />
          <span>Загрузка сводки…</span>
        </div>
      ) : (
        <div className="home-layout">
          <section className="home-main-column">
            <div className="section-heading">
              <h2>Недавние проекты</h2>
              <button type="button" className="link-button" onClick={() => onNavigate("projects")}>
                Все проекты <ArrowRight size={14} />
              </button>
            </div>
            <div className="repository-list">
              {recentProjects.map((p) => {
                const activityDate = p.latestAnalysisAt ?? p.lastSyncedAt;
                return (
                  <button
                    type="button"
                    className="repository-list-item"
                    key={p.id}
                    onClick={() => onOpenProject(p.id)}
                  >
                    <div className="repo-item-top">
                      <FolderGit2 size={17} />
                      <b>{p.name}</b>
                      <span className="repo-slug mono">{extractRepoSlug(p.repoUrl)}</span>
                      {p.latestAnalysisStatus && (
                        <span style={{ marginLeft: "auto" }}>
                          <StatusBadge value={p.latestAnalysisStatus} />
                        </span>
                      )}
                    </div>
                    <div className="repo-item-meta" style={{ marginTop: 10 }}>
                      <span>
                        <Activity size={13} />
                        {p.analysesCount} анализов
                      </span>
                      <span>
                        <AlertTriangle size={13} />
                        {p.latestFindingsCount} замечаний
                      </span>
                      <span>
                        <ShieldOff size={13} />
                        {p.disabledRulesCount} откл. правил
                      </span>
                      <span>
                        <Clock3 size={13} />
                        {formatDateTime(activityDate)}
                      </span>
                    </div>
                  </button>
                );
              })}
              {recentProjects.length === 0 && (
                <div className="empty-state">
                  Проектов пока нет. Создайте первый проект, чтобы подключить репозиторий GitHub.
                </div>
              )}
            </div>

            <div className="section-heading activity-heading">
              <h2>Недавняя активность</h2>
              <button type="button" className="link-button" onClick={() => onNavigate("analyses")}>
                Все анализы <ArrowRight size={14} />
              </button>
            </div>
            <div className="activity-feed">
              {recentAnalyses.map((a) => (
                <div className="activity-row" key={a.id}>
                  <div className={`activity-mark ${a.status.toLowerCase()}`}>
                    {a.status === "Completed" ? (
                      <Check size={14} />
                    ) : a.status === "Running" ? (
                      <Activity size={14} />
                    ) : a.status === "Failed" ? (
                      <X size={14} />
                    ) : (
                      <Clock3 size={14} />
                    )}
                  </div>
                  <div className="activity-row-body">
                    <p>
                      <b>Анализ #{a.id}</b> ·{" "}
                      <button
                        type="button"
                        className="inline-link"
                        onClick={() => onOpenProject(a.projectId)}
                      >
                        {a.projectName}
                      </button>{" "}
                      · <code className="mono">{shortCommitHash(a.commitHash)}</code>
                    </p>
                    {a.commitMessage && <small>{a.commitMessage}</small>}
                    <div className="activity-row-meta">
                      <span>{formatDateTime(a.createdAt)}</span>
                      <StatusBadge value={a.status} />
                    </div>
                  </div>
                </div>
              ))}
              {recentAnalyses.length === 0 && (
                <div className="empty-state">Анализы ещё не запускались.</div>
              )}
            </div>
          </section>

          <aside className="home-sidebar">
            <section className="side-card">
              <div className="side-card-heading">
                <h3>Сводка</h3>
                <span>{isAdmin && showAll ? "Все проекты" : "Мои проекты"}</span>
              </div>
              <div className="summary-stat">
                <span>Проекты</span>
                <b>{summary?.projectsCount ?? 0}</b>
              </div>
              <div className="summary-stat">
                <span>Анализы</span>
                <b>{summary?.analysesCount ?? 0}</b>
              </div>
              <div className="summary-stat">
                <span>Активные анализы</span>
                <b>{summary?.activeAnalysesCount ?? 0}</b>
              </div>
              <div className="summary-stat">
                <span>Замечания (последние)</span>
                <b>{summary?.totalFindingsCount ?? 0}</b>
              </div>
              <div className="severity-breakdown">
                <div className="severity-breakdown-row">
                  <span className="severity critical">Critical</span>
                  <b>{summary?.criticalCount ?? 0}</b>
                </div>
                <div className="severity-breakdown-row">
                  <span className="severity error">Error</span>
                  <b>{summary?.errorCount ?? 0}</b>
                </div>
                <div className="severity-breakdown-row">
                  <span className="severity warning">Warning</span>
                  <b>{summary?.warningCount ?? 0}</b>
                </div>
                <div className="severity-breakdown-row">
                  <span className="severity info">Info</span>
                  <b>{summary?.infoCount ?? 0}</b>
                </div>
              </div>
              <button
                type="button"
                className="link-button side-link"
                onClick={() => onNavigate("analyses")}
              >
                Открыть анализы <ArrowUpRight size={14} />
              </button>
            </section>

            <section className="side-card">
              <div className="side-card-heading">
                <h3>Быстрые ссылки</h3>
              </div>
              <button type="button" className="quick-link" onClick={() => onNavigate("projects")}>
                <FolderGit2 size={15} /> Проекты <ChevronRight size={14} />
              </button>
              <button type="button" className="quick-link" onClick={() => onNavigate("analyses")}>
                <Activity size={15} /> Анализы <ChevronRight size={14} />
              </button>
              <button type="button" className="quick-link" onClick={() => onNavigate("rules")}>
                <ShieldCheck size={15} /> Правила <ChevronRight size={14} />
              </button>
              <button type="button" className="quick-link" onClick={() => onNavigate("account")}>
                <Github size={15} /> Аккаунт и GitHub <ChevronRight size={14} />
              </button>
            </section>
          </aside>
        </div>
      )}
    </>
  );
}
