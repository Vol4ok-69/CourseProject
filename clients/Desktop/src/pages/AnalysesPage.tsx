import {
  AlertCircle,
  ChevronLeft,
  ChevronRight,
  FolderGit2,
  Loader2,
  RefreshCw
} from "lucide-react";
import { useCallback, useEffect, useRef, useState } from "react";
import { listGlobalAnalyses } from "../api/analysesApi";
import { formatApiError } from "../api/errors";
import { AnalysisResultsPanel } from "../components/AnalysisResultsPanel";
import { FindingDrawer } from "../components/FindingDrawer";
import { PageHeader } from "../components/PageHeader";
import { StatusBadge } from "../components/StatusBadge";
import type {
  AnalysisResultDto,
  AnalysisStatus,
  GlobalAnalysisListItemDto,
  PagedResultDto
} from "../types/api";
import { formatDateTime, shortCommitHash } from "../utils/format";

type StatusFilter = "All" | AnalysisStatus;

const PAGE_SIZE = 20;
const POLL_INTERVAL_MS = 4500;

interface AnalysesPageProps {
  isAdmin: boolean;
  onOpenProject: (projectId: number) => void;
  onToast: (message: string) => void;
}

export function AnalysesPage({ isAdmin, onOpenProject, onToast }: AnalysesPageProps) {
  const [showAll, setShowAll] = useState(false);
  const [statusFilter, setStatusFilter] = useState<StatusFilter>("All");
  const [page, setPage] = useState(1);

  const [result, setResult] = useState<PagedResultDto<GlobalAnalysisListItemDto> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [selectedId, setSelectedId] = useState<number | null>(null);
  const [resultsRefreshKey, setResultsRefreshKey] = useState(0);
  const [drawerFinding, setDrawerFinding] = useState<AnalysisResultDto | null>(null);

  const pollingRef = useRef(false);
  const previousStatusRef = useRef<Map<number, string>>(new Map());

  const loadAnalyses = useCallback(
    async (silent = false) => {
      if (!silent) {
        setLoading(true);
        setError(null);
      }
      try {
        const data = await listGlobalAnalyses({
          status: statusFilter === "All" ? undefined : statusFilter,
          all: isAdmin && showAll,
          page,
          pageSize: PAGE_SIZE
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
    [isAdmin, showAll, statusFilter, page]
  );

  useEffect(() => {
    void loadAnalyses(false);
  }, [loadAnalyses]);

  const items = result?.items ?? [];
  const totalCount = result?.totalCount ?? 0;
  const pageSize = result?.pageSize ?? PAGE_SIZE;
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));

  useEffect(() => {
    if (items.length === 0) {
      setSelectedId(null);
      return;
    }
    if (selectedId === null || !items.some((a) => a.id === selectedId)) {
      setSelectedId(items[0].id);
    }
  }, [items, selectedId]);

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

  const current = items.find((a) => a.id === selectedId) ?? null;

  return (
    <>
      <PageHeader
        title="Анализы"
        description="История запусков и результаты статического анализа по всем доступным проектам."
        action={
          <div className="welcome-actions">
            {isAdmin && (
              <div className="scope-toggle" role="group" aria-label="Область просмотра">
                <button
                  type="button"
                  className={`filter-pill ${!showAll ? "active" : ""}`}
                  onClick={() => {
                    setShowAll(false);
                    setPage(1);
                  }}
                >
                  Только мои
                </button>
                <button
                  type="button"
                  className={`filter-pill ${showAll ? "active" : ""}`}
                  onClick={() => {
                    setShowAll(true);
                    setPage(1);
                  }}
                >
                  Все
                </button>
              </div>
            )}
            <button
              type="button"
              className="gh-button"
              onClick={() => void loadAnalyses(false)}
              disabled={loading}
            >
              <RefreshCw size={14} className={loading ? "spin" : ""} /> Обновить
            </button>
          </div>
        }
      />

      <div className="standard-panel">
        <div className="panel-toolbar">
          <div>
            <b>История запусков</b>
            <small>
              {isAdmin && showAll ? "Все проекты системы" : "Проекты вашего пространства"}
              {hasActive && (
                <span className="polling-indicator">
                  <Loader2 size={12} className="spin" /> Обновление статусов…
                </span>
              )}
            </small>
          </div>
        </div>

        <div className="filter-bar" role="group" aria-label="Фильтр по статусу">
          {(["All", "Pending", "Running", "Completed", "Failed"] as const).map((st) => (
            <button
              type="button"
              key={st}
              className={`filter-pill ${statusFilter === st ? "active" : ""}`}
              onClick={() => {
                setStatusFilter(st);
                setPage(1);
              }}
            >
              {st === "All"
                ? "Все статусы"
                : st === "Pending"
                  ? "В очереди"
                  : st === "Running"
                    ? "Выполняется"
                    : st === "Completed"
                      ? "Завершён"
                      : "Ошибка"}
            </button>
          ))}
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
            <div className="table-head analysis-table">
              <span>АНАЛИЗ</span>
              <span>КОММИТ</span>
              <span>ДАТА</span>
              <span>РЕЗУЛЬТАТ</span>
              <span>СТАТУС</span>
            </div>

            {items.map((a) => (
              <button
                type="button"
                className={`table-line analysis-table ${current?.id === a.id ? "selected" : ""}`}
                key={a.id}
                onClick={() => setSelectedId(a.id)}
              >
                <span>
                  <b>
                    #{a.id} · {a.projectName}
                  </b>
                  {a.commitMessage && <small>{a.commitMessage}</small>}
                  {a.status === "Failed" && a.errorMessage && (
                    <small className="analysis-row-error">{a.errorMessage}</small>
                  )}
                </span>
                <code className="commit-hash">{shortCommitHash(a.commitHash)}</code>
                <span>{formatDateTime(a.createdAt)}</span>
                <span>
                  {a.findingsCount} замечаний
                  {a.criticalCount > 0 ? ` (${a.criticalCount} крит.)` : ""}
                </span>
                <StatusBadge value={a.status} />
              </button>
            ))}

            {items.length === 0 && (
              <div className="empty-state">Анализы с выбранными условиями не найдены.</div>
            )}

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
      </div>

      {current && (
        <div className="standard-panel selected-analysis">
          <div className="panel-toolbar">
            <div>
              <b>
                Анализ #{current.id} ·{" "}
                <button
                  type="button"
                  className="inline-link"
                  onClick={() => onOpenProject(current.projectId)}
                >
                  <FolderGit2 size={13} /> {current.projectName}
                </button>
              </b>
              <small>
                Коммит <code className="mono">{shortCommitHash(current.commitHash)}</code>
                {current.commitMessage ? ` · ${current.commitMessage}` : ""}
              </small>
            </div>
            <StatusBadge value={current.status} />
          </div>

          {current.status === "Failed" && current.errorMessage && (
            <div style={{ padding: "12px 16px 0" }}>
              <div className="alert-error" role="alert">
                <AlertCircle size={16} />
                <span>{current.errorMessage}</span>
              </div>
            </div>
          )}

          <AnalysisResultsPanel
            analysisId={current.id}
            refreshKey={resultsRefreshKey}
            onSelectFinding={(finding) => setDrawerFinding(finding)}
          />
        </div>
      )}

      {drawerFinding && current && (
        <FindingDrawer
          finding={drawerFinding}
          projectId={current.projectId}
          projectName={current.projectName}
          commitId={current.commitId}
          commitHash={current.commitHash}
          onClose={() => setDrawerFinding(null)}
          onToast={onToast}
        />
      )}
    </>
  );
}
