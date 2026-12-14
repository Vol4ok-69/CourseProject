import { AlertCircle, Check, Copy, Download, Loader2, RefreshCw, X } from "lucide-react";
import { useCallback, useEffect, useMemo, useState } from "react";
import { getAnalysisById } from "../api/analysesApi";
import { formatApiError } from "../api/errors";
import type { AnalysisResultDto, AnalyzerType, Severity } from "../types/api";
import { buildExportFilename, copyTextToClipboard, saveTextFile } from "../utils/fileExport";
import {
  extractRuleStats,
  filterFindingsForExport,
  serializeFindingsExport,
  type ExportGrouping,
  type FindingsExportOptions
} from "../utils/findingsExport";

const ALL_ANALYZERS: readonly AnalyzerType[] = ["CSharp", "Security", "Sql", "Database"];
const ALL_SEVERITIES: readonly Severity[] = ["Critical", "Error", "Warning", "Info"];
const PREVIEW_LIMIT = 25_000;

interface ExportFindingsModalProps {
  analysisId: number;
  projectName?: string;
  commitHash?: string;
  status?: string;
  createdAt?: string;
  completedAt?: string | null;
  onClose: () => void;
  onToast?: (message: string) => void;
}

export function ExportFindingsModal({
  analysisId,
  projectName,
  commitHash,
  status,
  createdAt,
  completedAt,
  onClose,
  onToast
}: ExportFindingsModalProps) {
  const [findings, setFindings] = useState<AnalysisResultDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [selectedRules, setSelectedRules] = useState<Set<string>>(() => new Set());
  const [selectedSeverities, setSelectedSeverities] = useState<Set<Severity>>(
    () => new Set(ALL_SEVERITIES)
  );
  const [selectedAnalyzers, setSelectedAnalyzers] = useState<Set<AnalyzerType>>(
    () => new Set(ALL_ANALYZERS)
  );
  const [ruleSearch, setRuleSearch] = useState("");
  const [excludedPathsRaw, setExcludedPathsRaw] = useState("");
  const [grouping, setGrouping] = useState<ExportGrouping>("flat");
  const [includeMetadata, setIncludeMetadata] = useState(true);
  const [prettyPrint, setPrettyPrint] = useState(true);
  const [showPreview, setShowPreview] = useState(true);
  const [copied, setCopied] = useState(false);

  const loadFullAnalysis = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const analysis = await getAnalysisById(analysisId);
      const list = analysis.results ?? [];
      setFindings(list);
      setSelectedRules(new Set(list.map((r) => r.rule)));
      setSelectedSeverities(new Set(ALL_SEVERITIES));
      setSelectedAnalyzers(new Set(ALL_ANALYZERS));
    } catch (err) {
      setError(formatApiError(err));
    } finally {
      setLoading(false);
    }
  }, [analysisId]);

  useEffect(() => {
    void loadFullAnalysis();
  }, [loadFullAnalysis]);

  const ruleStats = useMemo(() => extractRuleStats(findings), [findings]);

  const analyzerCounts = useMemo(() => {
    const counts: Record<AnalyzerType, number> = {
      CSharp: 0,
      Security: 0,
      Sql: 0,
      Database: 0
    };
    for (const item of findings) {
      counts[item.analyzerType] += 1;
    }
    return counts;
  }, [findings]);

  const severityCounts = useMemo(() => {
    const counts: Record<Severity, number> = {
      Critical: 0,
      Error: 0,
      Warning: 0,
      Info: 0
    };
    for (const item of findings) {
      counts[item.severity] += 1;
    }
    return counts;
  }, [findings]);

  const filteredRuleStats = useMemo(() => {
    const q = ruleSearch.trim().toLowerCase();
    if (!q) {
      return ruleStats;
    }
    return ruleStats.filter(
      (r) =>
        r.rule.toLowerCase().includes(q) || r.analyzerType.toLowerCase().includes(q)
    );
  }, [ruleStats, ruleSearch]);

  const excludedPathPatterns = useMemo(
    () =>
      excludedPathsRaw
        .split(",")
        .map((s) => s.trim())
        .filter((s) => s.length > 0),
    [excludedPathsRaw]
  );

  const exportOptions = useMemo<FindingsExportOptions>(
    () => ({
      selectedRules,
      selectedSeverities,
      selectedAnalyzers,
      excludedPathPatterns,
      grouping,
      includeMetadata,
      prettyPrint
    }),
    [
      selectedRules,
      selectedSeverities,
      selectedAnalyzers,
      excludedPathPatterns,
      grouping,
      includeMetadata,
      prettyPrint
    ]
  );

  const exportedFindings = useMemo(
    () => filterFindingsForExport(findings, exportOptions),
    [findings, exportOptions]
  );

  const uniqueFilesCount = useMemo(
    () => new Set(exportedFindings.map((f) => f.filePath)).size,
    [exportedFindings]
  );

  const serializedJson = useMemo(
    () =>
      serializeFindingsExport(findings, exportOptions, {
        analysisId,
        projectName,
        commitHash,
        status,
        createdAt,
        completedAt
      }),
    [findings, exportOptions, analysisId, projectName, commitHash, status, createdAt, completedAt]
  );

  const sizeKb = useMemo(
    () => Math.max(1, Math.round(new Blob([serializedJson]).size / 1024)),
    [serializedJson]
  );

  const previewText =
    serializedJson.length > PREVIEW_LIMIT
      ? `${serializedJson.slice(0, PREVIEW_LIMIT)}\n\n… (показаны первые ${PREVIEW_LIMIT.toLocaleString("ru-RU")} символов; при копировании и сохранении используется полный JSON)`
      : serializedJson;

  const toggleRule = (ruleCode: string) => {
    setSelectedRules((prev) => {
      const next = new Set(prev);
      if (next.has(ruleCode)) {
        next.delete(ruleCode);
      } else {
        next.add(ruleCode);
      }
      return next;
    });
  };

  const toggleSeverity = (sev: Severity) => {
    setSelectedSeverities((prev) => {
      const next = new Set(prev);
      if (next.has(sev)) {
        next.delete(sev);
      } else {
        next.add(sev);
      }
      return next;
    });
  };

  const toggleAnalyzer = (analyzer: AnalyzerType) => {
    setSelectedAnalyzers((prev) => {
      const next = new Set(prev);
      if (next.has(analyzer)) {
        next.delete(analyzer);
      } else {
        next.add(analyzer);
      }
      return next;
    });
  };

  const applyPresetAll = () => {
    setSelectedRules(new Set(ruleStats.map((r) => r.rule)));
    setSelectedSeverities(new Set(ALL_SEVERITIES));
    setSelectedAnalyzers(new Set(ALL_ANALYZERS));
  };

  const applyPresetCriticalError = () => {
    setSelectedRules(new Set(ruleStats.map((r) => r.rule)));
    setSelectedSeverities(new Set(["Critical", "Error"]));
    setSelectedAnalyzers(new Set(ALL_ANALYZERS));
  };

  const applyPresetNone = () => {
    setSelectedRules(new Set());
  };

  const handleCopyJson = async () => {
    const ok = await copyTextToClipboard(serializedJson);
    if (ok) {
      setCopied(true);
      window.setTimeout(() => setCopied(false), 1800);
      onToast?.(`JSON скопирован (${exportedFindings.length} замечаний)`);
    } else {
      onToast?.("Не удалось скопировать JSON в буфер обмена");
    }
  };

  const handleSaveJson = async () => {
    const filename = buildExportFilename(projectName, commitHash, analysisId, "json");
    const outcome = await saveTextFile(filename, serializedJson, "application/json;charset=utf-8");
    if (outcome === "saved") {
      onToast?.(`Экспорт сохранён в ${filename}`);
    }
  };

  return (
    <div className="modal-backdrop" onMouseDown={onClose}>
      <div
        className="modal modal-wide export-modal"
        onMouseDown={(e) => e.stopPropagation()}
        role="dialog"
        aria-modal="true"
        aria-label="Экспорт замечаний в JSON"
      >
        <div className="modal-head">
          <div>
            <span className="eyebrow">ЭКСПОРТ ЗАМЕЧАНИЙ</span>
            <h2>Экспорт анализа #{analysisId} в JSON</h2>
          </div>
          <button type="button" className="header-icon" onClick={onClose} aria-label="Закрыть">
            <X size={18} />
          </button>
        </div>

        {loading ? (
          <div className="loading-panel">
            <Loader2 size={18} className="spin" />
            <span>Загрузка всех замечаний анализа…</span>
          </div>
        ) : error ? (
          <div style={{ padding: "12px 0" }}>
            <div className="alert-error" role="alert">
              <AlertCircle size={16} />
              <span>{error}</span>
            </div>
            <div className="modal-actions">
              <button type="button" className="gh-button" onClick={() => void loadFullAnalysis()}>
                <RefreshCw size={14} /> Повторить
              </button>
            </div>
          </div>
        ) : (
          <div className="export-modal-body">
            <div className="export-presets">
              <button type="button" className="gh-button compact" onClick={applyPresetAll}>
                Выбрать все
              </button>
              <button type="button" className="gh-button compact" onClick={applyPresetCriticalError}>
                Только Critical + Error
              </button>
              <button type="button" className="gh-button compact" onClick={applyPresetNone}>
                Снять все
              </button>
            </div>

            <div className="export-filters-grid">
              <div className="export-filter-group">
                <label>Анализаторы</label>
                <div className="filter-pills-wrap">
                  {ALL_ANALYZERS.map((a) => (
                    <button
                      type="button"
                      key={a}
                      className={`filter-pill ${selectedAnalyzers.has(a) ? "active" : ""}`}
                      onClick={() => toggleAnalyzer(a)}
                    >
                      {a} ({analyzerCounts[a]})
                    </button>
                  ))}
                </div>
              </div>

              <div className="export-filter-group">
                <label>Критичность</label>
                <div className="filter-pills-wrap">
                  {ALL_SEVERITIES.map((s) => (
                    <button
                      type="button"
                      key={s}
                      className={`filter-pill ${selectedSeverities.has(s) ? "active" : ""}`}
                      onClick={() => toggleSeverity(s)}
                    >
                      {s} ({severityCounts[s]})
                    </button>
                  ))}
                </div>
              </div>
            </div>

            <div className="export-rules-section">
              <div className="export-rules-header">
                <label>Правила ({selectedRules.size} из {ruleStats.length})</label>
                <div className="welcome-actions">
                  <button
                    type="button"
                    className="inline-link"
                    onClick={() => setSelectedRules(new Set(ruleStats.map((r) => r.rule)))}
                  >
                    Все правила
                  </button>
                  <button type="button" className="inline-link" onClick={applyPresetNone}>
                    Ни одного
                  </button>
                </div>
              </div>

              <input
                type="text"
                className="field"
                placeholder="Поиск по коду правила или анализатору..."
                value={ruleSearch}
                onChange={(e) => setRuleSearch(e.target.value)}
                aria-label="Поиск по коду правила"
              />

              <div className="export-rules-list" role="group" aria-label="Список правил для экспорта">
                {filteredRuleStats.map((stat) => (
                  <label key={stat.rule} className="export-rule-item">
                    <input
                      type="checkbox"
                      checked={selectedRules.has(stat.rule)}
                      onChange={() => toggleRule(stat.rule)}
                    />
                    <span className="rule-code">{stat.rule}</span>
                    <span className="export-rule-meta">
                      {stat.analyzerType} · {stat.count}
                    </span>
                  </label>
                ))}
                {filteredRuleStats.length === 0 && (
                  <div className="empty-state" style={{ padding: 12 }}>
                    Правила не найдены.
                  </div>
                )}
              </div>
            </div>

            <div className="export-options-row">
              <div className="export-filter-group" style={{ flex: 1 }}>
                <label htmlFor="export-exclude-paths">Исключить пути (через запятую)</label>
                <input
                  id="export-exclude-paths"
                  type="text"
                  className="field"
                  placeholder="tests/, Migrations/"
                  value={excludedPathsRaw}
                  onChange={(e) => setExcludedPathsRaw(e.target.value)}
                />
              </div>

              <div className="export-filter-group">
                <label>Структура JSON</label>
                <div className="filter-pills-wrap">
                  {(
                    [
                      { id: "flat", label: "Плоский список" },
                      { id: "byFile", label: "По файлам" },
                      { id: "byRule", label: "По правилам" }
                    ] as const
                  ).map((opt) => (
                    <button
                      type="button"
                      key={opt.id}
                      className={`filter-pill ${grouping === opt.id ? "active" : ""}`}
                      onClick={() => setGrouping(opt.id)}
                    >
                      {opt.label}
                    </button>
                  ))}
                </div>
              </div>
            </div>

            <div className="export-checkboxes">
              <label className="export-check">
                <input
                  type="checkbox"
                  checked={includeMetadata}
                  onChange={(e) => setIncludeMetadata(e.target.checked)}
                />
                <span>Включить метаданные и сводку</span>
              </label>
              <label className="export-check">
                <input
                  type="checkbox"
                  checked={prettyPrint}
                  onChange={(e) => setPrettyPrint(e.target.checked)}
                />
                <span>Форматированный JSON</span>
              </label>
            </div>

            <div className="export-summary-bar">
              <span>
                В экспорт попадёт: <b>{exportedFindings.length}</b> из <b>{findings.length}</b>{" "}
                замечаний · Файлов: <b>{uniqueFilesCount}</b> · Размер: <b>~{sizeKb} КБ</b>
              </span>
              <button
                type="button"
                className="inline-link"
                onClick={() => setShowPreview((v) => !v)}
              >
                {showPreview ? "Скрыть предпросмотр" : "Показать предпросмотр"}
              </button>
            </div>

            {showPreview && (
              <pre className="export-json-preview" aria-label="Предпросмотр JSON">
                {previewText}
              </pre>
            )}
          </div>
        )}

        <div className="modal-actions">
          <button type="button" className="gh-button" onClick={onClose}>
            Отмена
          </button>
          <button
            type="button"
            className="gh-button"
            disabled={loading || !!error || exportedFindings.length === 0}
            onClick={() => void handleCopyJson()}
          >
            {copied ? <Check size={14} /> : <Copy size={14} />}
            Копировать JSON
          </button>
          <button
            type="button"
            className="gh-button primary"
            disabled={loading || !!error || exportedFindings.length === 0}
            onClick={() => void handleSaveJson()}
          >
            <Download size={14} />
            Сохранить .json
          </button>
        </div>
      </div>
    </div>
  );
}
