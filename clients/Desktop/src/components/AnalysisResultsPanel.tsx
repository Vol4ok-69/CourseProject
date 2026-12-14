import {
  AlertCircle,
  ArrowDown,
  ArrowUp,
  ChevronLeft,
  ChevronRight,
  Download,
  Loader2,
  Sparkles
} from "lucide-react";
import { useCallback, useEffect, useState } from "react";
import { queryAnalysisResults } from "../api/analysesApi";
import { formatApiError } from "../api/errors";
import type { AnalysisResultDto, PagedResultDto, Severity } from "../types/api";
import { ExportFindingsModal } from "./ExportFindingsModal";
import { PromptBuilderModal } from "./PromptBuilderModal";
import { SeverityBadge } from "./SeverityBadge";

type SeverityFilter = "All" | Severity;
type SortField = "severity" | "lineNumber" | "filePath" | "id";
type SortOrder = "asc" | "desc";

const RESULTS_PAGE_SIZE = 20;

interface AnalysisResultsPanelProps {
  analysisId: number;
  refreshKey?: number;
  projectName?: string;
  commitHash?: string;
  analysisStatus?: string;
  createdAt?: string;
  completedAt?: string | null;
  onSelectFinding: (finding: AnalysisResultDto) => void;
  onToast?: (message: string) => void;
}

export function AnalysisResultsPanel({
  analysisId,
  refreshKey = 0,
  projectName,
  commitHash,
  analysisStatus,
  createdAt,
  completedAt,
  onSelectFinding,
  onToast
}: AnalysisResultsPanelProps) {
  const [severityFilter, setSeverityFilter] = useState<SeverityFilter>("All");
  const [sortBy, setSortBy] = useState<SortField>("severity");
  const [sortOrder, setSortOrder] = useState<SortOrder>("desc");
  const [page, setPage] = useState(1);
  const [exportOpen, setExportOpen] = useState(false);
  const [promptOpen, setPromptOpen] = useState(false);

  const [result, setResult] = useState<PagedResultDto<AnalysisResultDto> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    setPage(1);
  }, [analysisId, severityFilter, sortBy, sortOrder]);

  const loadResults = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const data = await queryAnalysisResults(analysisId, {
        severities: severityFilter === "All" ? null : [severityFilter],
        sortBy,
        sortOrder,
        page,
        pageSize: RESULTS_PAGE_SIZE
      });
      setResult(data);
    } catch (err) {
      setError(formatApiError(err));
    } finally {
      setLoading(false);
    }
  }, [analysisId, severityFilter, sortBy, sortOrder, page]);

  useEffect(() => {
    void loadResults();
  }, [loadResults, refreshKey]);

  const items = result?.items ?? [];
  const totalCount = result?.totalCount ?? 0;
  const pageSize = result?.pageSize ?? RESULTS_PAGE_SIZE;
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));

  return (
    <div className="results-panel">
      <div className="results-toolbar">
        <div className="results-filters" role="group" aria-label="Фильтр по критичности">
          {(["All", "Critical", "Error", "Warning", "Info"] as const).map((sev) => (
            <button
              type="button"
              key={sev}
              className={`filter-pill ${severityFilter === sev ? "active" : ""}`}
              onClick={() => setSeverityFilter(sev)}
            >
              {sev === "All" ? "Все" : sev}
            </button>
          ))}
        </div>

        <div className="results-sort">
          <select
            className="select-field compact-select"
            value={sortBy}
            onChange={(e) => setSortBy(e.target.value as SortField)}
            aria-label="Поле сортировки"
          >
            <option value="severity">По критичности</option>
            <option value="filePath">По файлу</option>
            <option value="lineNumber">По строке</option>
            <option value="id">По ID</option>
          </select>
          <button
            type="button"
            className="gh-button compact"
            onClick={() => setSortOrder((o) => (o === "desc" ? "asc" : "desc"))}
            title={sortOrder === "desc" ? "По убыванию" : "По возрастанию"}
          >
            {sortOrder === "desc" ? <ArrowDown size={13} /> : <ArrowUp size={13} />}
            {sortOrder === "desc" ? "Убыв." : "Возр."}
          </button>
          <button
            type="button"
            className="gh-button compact"
            disabled={loading || (severityFilter === "All" && totalCount === 0)}
            onClick={() => setExportOpen(true)}
          >
            <Download size={13} /> Экспорт JSON
          </button>
          <button
            type="button"
            className="gh-button compact primary"
            disabled={loading || (severityFilter === "All" && totalCount === 0)}
            onClick={() => setPromptOpen(true)}
          >
            <Sparkles size={13} /> Собрать промпт
          </button>
        </div>
      </div>

      {error && (
        <div style={{ padding: "12px 16px" }}>
          <div className="alert-error" role="alert">
            <AlertCircle size={16} />
            <span>{error}</span>
          </div>
        </div>
      )}

      {loading && !result ? (
        <div className="loading-panel" style={{ border: 0, borderRadius: 0 }}>
          <Loader2 size={16} className="spin" />
          <span>Загрузка замечаний…</span>
        </div>
      ) : (
        <>
          <div className="finding-list">
            {items.map((f) => (
              <button
                type="button"
                className="finding-row"
                key={f.id}
                onClick={() => onSelectFinding(f)}
              >
                <SeverityBadge value={f.severity} />
                <div>
                  <b>
                    {f.rule}
                    {f.diagnosticCode && (
                      <code className="diagnostic-code-badge">{f.diagnosticCode}</code>
                    )}{" "}
                    · {f.message}
                  </b>
                  <small className="mono">
                    {f.analyzerType} · {f.filePath}:{f.lineNumber}
                    {f.columnNumber && f.columnNumber > 0 ? `:${f.columnNumber}` : ""}
                  </small>
                </div>
                <ChevronRight size={15} />
              </button>
            ))}
            {items.length === 0 && (
              <div className="empty-state">
                {severityFilter === "All"
                  ? "Для этого анализа замечаний не обнаружено."
                  : `Замечаний с уровнем ${severityFilter} не найдено.`}
              </div>
            )}
          </div>

          <div className="pagination-bar">
            <span className="pagination-info">
              Замечаний: <b>{totalCount}</b> · Страница <b>{page}</b> из <b>{totalPages}</b>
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

      {exportOpen && (
        <ExportFindingsModal
          analysisId={analysisId}
          projectName={projectName}
          commitHash={commitHash}
          status={analysisStatus}
          createdAt={createdAt}
          completedAt={completedAt}
          onClose={() => setExportOpen(false)}
          onToast={onToast}
        />
      )}

      {promptOpen && (
        <PromptBuilderModal
          analysisId={analysisId}
          projectName={projectName}
          commitHash={commitHash}
          onClose={() => setPromptOpen(false)}
          onToast={onToast}
        />
      )}
    </div>
  );
}
