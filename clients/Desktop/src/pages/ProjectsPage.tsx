import {
  AlertCircle,
  ChevronLeft,
  ChevronRight,
  FolderGit2,
  Loader2,
  Plus,
  RefreshCw,
  Search
} from "lucide-react";
import { useCallback, useEffect, useMemo, useState } from "react";
import { formatApiError } from "../api/errors";
import { listProjects } from "../api/projectsApi";
import { PageHeader } from "../components/PageHeader";
import type { PagedResultDto, ProjectDto } from "../types/api";
import { extractRepoSlug } from "../utils/format";

interface ProjectsPageProps {
  isAdmin: boolean;
  query: string;
  refreshKey: number;
  onQueryChange: (value: string) => void;
  onSelect: (project: ProjectDto) => void;
  onNew: () => void;
}

const DEFAULT_PAGE_SIZE = 20;

export function ProjectsPage({
  isAdmin,
  query,
  refreshKey,
  onQueryChange,
  onSelect,
  onNew
}: ProjectsPageProps) {
  const [showAll, setShowAll] = useState(false);
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<PagedResultDto<ProjectDto> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const data = await listProjects({
        all: isAdmin && showAll,
        page,
        pageSize: DEFAULT_PAGE_SIZE
      });
      setResult(data);
    } catch (err) {
      setError(formatApiError(err));
    } finally {
      setLoading(false);
    }
  }, [isAdmin, showAll, page]);

  useEffect(() => {
    void load();
  }, [load, refreshKey]);

  const items = result?.items ?? [];
  const totalCount = result?.totalCount ?? 0;
  const pageSize = result?.pageSize ?? DEFAULT_PAGE_SIZE;
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));

  const filtered = useMemo(() => {
    const q = query.trim().toLowerCase();
    if (!q) {
      return items;
    }
    return items.filter(
      (p) => p.name.toLowerCase().includes(q) || p.repoUrl.toLowerCase().includes(q)
    );
  }, [items, query]);

  return (
    <>
      <PageHeader
        title="Проекты"
        description="Список подключённых проектов и переход к их анализам, коммитам и правилам."
        action={
          <div className="welcome-actions">
            <button
              type="button"
              className="gh-button"
              onClick={() => void load()}
              disabled={loading}
            >
              <RefreshCw size={14} className={loading ? "spin" : ""} /> Обновить
            </button>
            <button type="button" className="gh-button primary" onClick={onNew}>
              <Plus size={14} /> Создать проект
            </button>
          </div>
        }
      />

      <div className="projects-toolbar">
        <div className="projects-search">
          <Search size={15} />
          <input
            value={query}
            onChange={(e) => onQueryChange(e.target.value)}
            placeholder="Фильтр по названию или URL репозитория…"
          />
        </div>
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
      </div>

      {error && (
        <div className="alert-error" role="alert" style={{ marginBottom: 14 }}>
          <AlertCircle size={16} />
          <span>{error}</span>
        </div>
      )}

      {loading && !result ? (
        <div className="loading-panel">
          <Loader2 size={18} className="spin" />
          <span>Загрузка проектов…</span>
        </div>
      ) : (
        <>
          <div className="repository-list">
            {filtered.map((p) => (
              <button
                type="button"
                className="repository-list-item"
                key={p.id}
                onClick={() => onSelect(p)}
              >
                <div className="repo-item-top">
                  <FolderGit2 size={17} />
                  <b>{p.name}</b>
                  <span className="visibility">#{p.id}</span>
                  <span className="repo-slug mono" style={{ marginLeft: "auto" }}>
                    {extractRepoSlug(p.repoUrl)}
                  </span>
                </div>
                <p className="mono">{p.repoUrl}</p>
              </button>
            ))}
            {filtered.length === 0 && (
              <div className="empty-state">
                {items.length === 0
                  ? "Проектов пока нет. Нажмите «Создать проект», чтобы добавить репозиторий."
                  : "На текущей странице нет проектов, соответствующих фильтру."}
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
    </>
  );
}
