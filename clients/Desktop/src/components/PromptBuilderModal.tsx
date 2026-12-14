import {
  AlertCircle,
  AlertTriangle,
  BookmarkPlus,
  Check,
  Copy,
  Download,
  Loader2,
  RefreshCw,
  RotateCcw,
  Sparkles,
  Trash2,
  X
} from "lucide-react";
import { useCallback, useEffect, useMemo, useState } from "react";
import { getAnalysisById } from "../api/analysesApi";
import { formatApiError } from "../api/errors";
import type { AnalysisResultDto, AnalyzerType, Severity } from "../types/api";
import { buildExportFilename, copyTextToClipboard, saveTextFile } from "../utils/fileExport";
import { extractRuleStats } from "../utils/findingsExport";
import {
  BUILT_IN_PROMPT_PRESETS,
  buildFixPrompt,
  clonePromptConfig,
  createDefaultPromptConfig,
  estimatePromptTokens,
  loadCustomPromptPresets,
  loadSavedExtraInstructions,
  saveCustomPromptPresets,
  saveExtraInstructions,
  type PromptBuilderConfig,
  type PromptFileScope,
  type PromptGrouping,
  type PromptGuardrails,
  type PromptLanguage,
  type PromptMode,
  type PromptPreset
} from "../utils/promptBuilder";

const ALL_ANALYZERS: readonly AnalyzerType[] = ["CSharp", "Security", "Sql", "Database"];
const ALL_SEVERITIES: readonly Severity[] = ["Critical", "Error", "Warning", "Info"];
const LARGE_PROMPT_TOKEN_THRESHOLD = 6000;

type MainTab = "scope" | "constraints" | "format";
type SelectionTab = "rules" | "files" | "findings";

interface PromptBuilderModalProps {
  analysisId: number;
  projectName?: string;
  commitHash?: string;
  onClose: () => void;
  onToast?: (message: string) => void;
}

export function PromptBuilderModal({
  analysisId,
  projectName,
  commitHash,
  onClose,
  onToast
}: PromptBuilderModalProps) {
  const [findings, setFindings] = useState<AnalysisResultDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [customPresets, setCustomPresets] = useState<PromptPreset[]>(() =>
    loadCustomPromptPresets()
  );
  const [activePresetId, setActivePresetId] = useState<string>("safe-fix");
  const [config, setConfig] = useState<PromptBuilderConfig>(() =>
    createDefaultPromptConfig({
      extraInstructions: loadSavedExtraInstructions()
    })
  );

  const [selectedAnalyzers, setSelectedAnalyzers] = useState<Set<AnalyzerType>>(
    () => new Set(ALL_ANALYZERS)
  );
  const [selectedSeverities, setSelectedSeverities] = useState<Set<Severity>>(
    () => new Set(ALL_SEVERITIES)
  );
  const [selectedRules, setSelectedRules] = useState<Set<string>>(() => new Set());
  const [selectedFiles, setSelectedFiles] = useState<Set<string>>(() => new Set());
  const [excludedFindingIds, setExcludedFindingIds] = useState<Set<number>>(() => new Set());

  const [mainTab, setMainTab] = useState<MainTab>("scope");
  const [selectionTab, setSelectionTab] = useState<SelectionTab>("rules");
  const [ruleSearch, setRuleSearch] = useState("");
  const [fileSearch, setFileSearch] = useState("");

  const [manualOverride, setManualOverride] = useState<string | null>(null);
  const [copied, setCopied] = useState(false);

  const [savingPresetOpen, setSavingPresetOpen] = useState(false);
  const [newPresetName, setNewPresetName] = useState("");

  const loadFullAnalysis = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const analysis = await getAnalysisById(analysisId);
      const list = analysis.results ?? [];
      setFindings(list);
      setSelectedAnalyzers(new Set(ALL_ANALYZERS));
      setSelectedSeverities(new Set(ALL_SEVERITIES));
      setSelectedRules(new Set(list.map((r) => r.rule)));
      setSelectedFiles(new Set(list.map((r) => r.filePath)));
      setExcludedFindingIds(new Set());
      setManualOverride(null);
    } catch (err) {
      setError(formatApiError(err));
    } finally {
      setLoading(false);
    }
  }, [analysisId]);

  useEffect(() => {
    void loadFullAnalysis();
  }, [loadFullAnalysis]);

  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key === "Escape") {
        onClose();
      }
    };
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, [onClose]);

  const ruleStats = useMemo(() => extractRuleStats(findings), [findings]);

  const fileStats = useMemo(() => {
    const map = new Map<string, number>();
    for (const item of findings) {
      map.set(item.filePath, (map.get(item.filePath) ?? 0) + 1);
    }
    return Array.from(map.entries())
      .map(([filePath, count]) => ({ filePath, count }))
      .sort((a, b) => a.filePath.localeCompare(b.filePath));
  }, [findings]);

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

  const filteredFileStats = useMemo(() => {
    const q = fileSearch.trim().toLowerCase();
    if (!q) {
      return fileStats;
    }
    return fileStats.filter((f) => f.filePath.toLowerCase().includes(q));
  }, [fileStats, fileSearch]);

  const candidateFindings = useMemo(() => {
    return findings.filter((item) => {
      if (!selectedAnalyzers.has(item.analyzerType)) {
        return false;
      }
      if (!selectedSeverities.has(item.severity)) {
        return false;
      }
      if (!selectedRules.has(item.rule)) {
        return false;
      }
      if (!selectedFiles.has(item.filePath)) {
        return false;
      }
      return true;
    });
  }, [findings, selectedAnalyzers, selectedSeverities, selectedRules, selectedFiles]);

  const selectedFindings = useMemo(
    () => candidateFindings.filter((item) => !excludedFindingIds.has(item.id)),
    [candidateFindings, excludedFindingIds]
  );

  const selectedFilesCount = useMemo(() => {
    const set = new Set<string>();
    for (const item of selectedFindings) {
      set.add(item.filePath);
    }
    return set.size;
  }, [selectedFindings]);

  const generatedPrompt = useMemo(
    () =>
      buildFixPrompt(selectedFindings, config, {
        analysisId,
        projectName,
        commitHash
      }),
    [selectedFindings, config, analysisId, projectName, commitHash]
  );

  const displayedPrompt = manualOverride ?? generatedPrompt;
  const tokenCount = useMemo(() => estimatePromptTokens(displayedPrompt), [displayedPrompt]);

  const allPresets = useMemo(
    () => [...BUILT_IN_PROMPT_PRESETS, ...customPresets],
    [customPresets]
  );

  const activePreset = useMemo(
    () => allPresets.find((p) => p.id === activePresetId) ?? null,
    [allPresets, activePresetId]
  );

  const applyPreset = (preset: PromptPreset) => {
    setActivePresetId(preset.id);
    setConfig(clonePromptConfig(preset.config));
    setManualOverride(null);
    setExcludedFindingIds(new Set());
    setSelectedFiles(new Set(findings.map((f) => f.filePath)));

    if (preset.filterSeverities && preset.filterSeverities.length > 0) {
      setSelectedSeverities(new Set(preset.filterSeverities));
    } else {
      setSelectedSeverities(new Set(ALL_SEVERITIES));
    }

    if (preset.filterAnalyzers || preset.filterRules) {
      const targetAnalyzers = new Set<AnalyzerType>(preset.filterAnalyzers ?? []);
      const targetRuleCodes = new Set<string>(preset.filterRules ?? []);
      const nextRules = new Set<string>();

      for (const item of findings) {
        if (targetAnalyzers.has(item.analyzerType) || targetRuleCodes.has(item.rule)) {
          nextRules.add(item.rule);
          targetAnalyzers.add(item.analyzerType);
        }
      }

      setSelectedAnalyzers(
        targetAnalyzers.size > 0 ? targetAnalyzers : new Set(ALL_ANALYZERS)
      );
      setSelectedRules(nextRules);
    } else {
      setSelectedAnalyzers(new Set(ALL_ANALYZERS));
      setSelectedRules(new Set(findings.map((f) => f.rule)));
    }
  };

  const handlePresetSelectChange = (presetId: string) => {
    const found = allPresets.find((p) => p.id === presetId);
    if (found) {
      applyPreset(found);
    }
  };

  const updateConfig = (patch: Partial<PromptBuilderConfig>) => {
    setActivePresetId("");
    setConfig((prev) => ({ ...prev, ...patch }));
  };

  const updateGuardrail = <K extends keyof PromptGuardrails>(
    key: K,
    value: PromptGuardrails[K]
  ) => {
    setActivePresetId("");
    setConfig((prev) => ({
      ...prev,
      guardrails: {
        ...prev.guardrails,
        [key]: value
      }
    }));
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

  const toggleSeverity = (severity: Severity) => {
    setSelectedSeverities((prev) => {
      const next = new Set(prev);
      if (next.has(severity)) {
        next.delete(severity);
      } else {
        next.add(severity);
      }
      return next;
    });
  };

  const toggleRule = (rule: string) => {
    setSelectedRules((prev) => {
      const next = new Set(prev);
      if (next.has(rule)) {
        next.delete(rule);
      } else {
        next.add(rule);
      }
      return next;
    });
  };

  const toggleFile = (filePath: string) => {
    setSelectedFiles((prev) => {
      const next = new Set(prev);
      if (next.has(filePath)) {
        next.delete(filePath);
      } else {
        next.add(filePath);
      }
      return next;
    });
  };

  const toggleFinding = (findingId: number) => {
    setExcludedFindingIds((prev) => {
      const next = new Set(prev);
      if (next.has(findingId)) {
        next.delete(findingId);
      } else {
        next.add(findingId);
      }
      return next;
    });
  };

  const handleSaveCustomPreset = () => {
    const name = newPresetName.trim();
    if (!name) {
      return;
    }
    const preset: PromptPreset = {
      id: `custom-${Date.now()}`,
      name,
      description: "Пользовательский пресет",
      isBuiltIn: false,
      config: clonePromptConfig(config)
    };
    const next = [...customPresets, preset];
    setCustomPresets(next);
    saveCustomPromptPresets(next);
    setActivePresetId(preset.id);
    setNewPresetName("");
    setSavingPresetOpen(false);
    onToast?.(`Пресет «${name}» сохранён`);
  };

  const handleDeleteCustomPreset = (presetId: string) => {
    const next = customPresets.filter((p) => p.id !== presetId);
    setCustomPresets(next);
    saveCustomPromptPresets(next);
    if (activePresetId === presetId) {
      setActivePresetId("");
    }
  };

  const handleCopyPrompt = async () => {
    const ok = await copyTextToClipboard(displayedPrompt);
    if (ok) {
      setCopied(true);
      window.setTimeout(() => setCopied(false), 1800);
      onToast?.(
        `Промпт скопирован (${selectedFindings.length} замечаний, ~${tokenCount} токенов)`
      );
    } else {
      onToast?.("Не удалось скопировать промпт в буфер обмена");
    }
  };

  const handleSaveMarkdown = async () => {
    const filename = buildExportFilename(projectName, commitHash, analysisId, "md");
    const status = await saveTextFile(filename, displayedPrompt, "text/markdown;charset=utf-8");
    if (status === "saved") {
      onToast?.(`Промпт сохранён: ${filename}`);
    }
  };

  const handleSelectAllCurrentTab = () => {
    if (selectionTab === "rules") {
      setSelectedRules(new Set(ruleStats.map((r) => r.rule)));
    } else if (selectionTab === "files") {
      setSelectedFiles(new Set(fileStats.map((f) => f.filePath)));
    } else {
      setExcludedFindingIds(new Set());
    }
  };

  const handleClearCurrentTab = () => {
    if (selectionTab === "rules") {
      setSelectedRules(new Set());
    } else if (selectionTab === "files") {
      setSelectedFiles(new Set());
    } else {
      setExcludedFindingIds(new Set(candidateFindings.map((f) => f.id)));
    }
  };

  const modeSummaryLabel =
    config.mode === "fix"
      ? "Исправить"
      : config.mode === "planFirst"
        ? "Сначала план"
        : "Только аудит";
  const gitProtected =
    config.guardrails.noGitCommit ||
    config.guardrails.noGitPush ||
    config.guardrails.noGitDestructive;
  const testSummaryLabel = config.guardrails.runTests
    ? `Тесты: ${config.guardrails.testCommand.trim() || "dotnet test"}`
    : "Без запуска тестов";

  const actionDisabled =
    loading ||
    !!error ||
    (selectedFindings.length === 0 && manualOverride === null) ||
    displayedPrompt.trim().length === 0;

  return (
    <div className="modal-backdrop" role="presentation" onMouseDown={onClose}>
      <div
        className="modal modal-wide prompt-builder-modal"
        role="dialog"
        aria-modal="true"
        aria-label="Конструктор промпта"
        onMouseDown={(e) => e.stopPropagation()}
      >
        <div className="modal-head pb-header">
          <div className="prompt-modal-title">
            <Sparkles size={16} />
            <h3>Конструктор промпта · Анализ #{analysisId}</h3>
          </div>

          <div className="pb-header-controls">
            <div className="pb-preset-select-wrap">
              <select
                className="select-field pb-preset-select"
                aria-label="Пресет промпта"
                value={activePresetId}
                onChange={(e) => handlePresetSelectChange(e.target.value)}
                title={activePreset?.description ?? "Своя конфигурация"}
              >
                {activePresetId === "" && <option value="">Своя конфигурация</option>}
                <optgroup label="Встроенные пресеты">
                  {BUILT_IN_PROMPT_PRESETS.map((preset) => (
                    <option key={preset.id} value={preset.id}>
                      {preset.name}
                    </option>
                  ))}
                </optgroup>
                {customPresets.length > 0 && (
                  <optgroup label="Пользовательские">
                    {customPresets.map((preset) => (
                      <option key={preset.id} value={preset.id}>
                        {preset.name}
                      </option>
                    ))}
                  </optgroup>
                )}
              </select>

              <button
                type="button"
                className="header-icon"
                aria-label="Сохранить пресет"
                title="Сохранить пресет"
                disabled={loading || !!error}
                onClick={() => setSavingPresetOpen((v) => !v)}
              >
                <BookmarkPlus size={15} />
              </button>

              {activePreset && !activePreset.isBuiltIn && (
                <button
                  type="button"
                  className="header-icon prompt-preset-delete"
                  onClick={() => handleDeleteCustomPreset(activePreset.id)}
                  aria-label={`Удалить пресет ${activePreset.name}`}
                  title="Удалить пресет"
                >
                  <Trash2 size={15} />
                </button>
              )}

              {savingPresetOpen && (
                <div className="pb-preset-popover" role="region" aria-label="Сохранение пресета">
                  <input
                    type="text"
                    className="field"
                    placeholder="Название пресета"
                    value={newPresetName}
                    onChange={(e) => setNewPresetName(e.target.value)}
                    aria-label="Название пресета"
                  />
                  <div className="pb-preset-popover-actions">
                    <button
                      type="button"
                      className="gh-button compact primary"
                      disabled={newPresetName.trim().length === 0}
                      onClick={handleSaveCustomPreset}
                    >
                      Сохранить
                    </button>
                    <button
                      type="button"
                      className="gh-button compact"
                      onClick={() => {
                        setSavingPresetOpen(false);
                        setNewPresetName("");
                      }}
                    >
                      Отмена
                    </button>
                  </div>
                </div>
              )}
            </div>

            <button type="button" className="header-icon" onClick={onClose} aria-label="Закрыть">
              <X size={16} />
            </button>
          </div>
        </div>

        {loading ? (
          <div className="loading-panel" style={{ margin: "12px 0" }}>
            <Loader2 size={16} className="spin" />
            <span>Загрузка всех замечаний анализа…</span>
          </div>
        ) : error ? (
          <div style={{ display: "grid", gap: 10, margin: "12px 0" }}>
            <div className="alert-error" role="alert">
              <AlertCircle size={16} />
              <span>{error}</span>
            </div>
            <div>
              <button
                type="button"
                className="gh-button compact"
                onClick={() => void loadFullAnalysis()}
              >
                <RefreshCw size={13} /> Повторить
              </button>
            </div>
          </div>
        ) : (
          <div className="prompt-builder-grid">
            <div className="prompt-builder-controls">
              <div className="pb-main-tabs" role="tablist" aria-label="Разделы конструктора">
                {(
                  [
                    ["scope", "Область"],
                    ["constraints", "Ограничения"],
                    ["format", "Формат"]
                  ] as [MainTab, string][]
                ).map(([tab, label]) => (
                  <button
                    key={tab}
                    type="button"
                    role="tab"
                    aria-selected={mainTab === tab}
                    className={`pb-main-tab ${mainTab === tab ? "active" : ""}`}
                    onClick={() => setMainTab(tab)}
                  >
                    {label}
                  </button>
                ))}
              </div>

              {mainTab === "scope" && (
                <div className="pb-scope-tab">
                  <div className="pb-chip-row" role="group" aria-label="Фильтр по критичности">
                    {ALL_SEVERITIES.map((sev) => (
                      <button
                        key={sev}
                        type="button"
                        className={`pb-chip ${selectedSeverities.has(sev) ? "active" : "muted"}`}
                        onClick={() => toggleSeverity(sev)}
                      >
                        <span className={`pb-sev-dot ${sev.toLowerCase()}`} aria-hidden="true" />
                        <span>{sev}</span>
                        <span className="pb-chip-count">{severityCounts[sev]}</span>
                      </button>
                    ))}
                  </div>

                  <div className="pb-chip-row" role="group" aria-label="Фильтр по анализаторам">
                    {ALL_ANALYZERS.map((analyzer) => (
                      <button
                        key={analyzer}
                        type="button"
                        className={`pb-chip ${selectedAnalyzers.has(analyzer) ? "active" : "muted"}`}
                        onClick={() => toggleAnalyzer(analyzer)}
                      >
                        <span>{analyzer}</span>
                        <span className="pb-chip-count">{analyzerCounts[analyzer]}</span>
                      </button>
                    ))}
                  </div>

                  <div className="pb-subtabs-row">
                    <div className="pb-subtabs" role="tablist" aria-label="Отбор замечаний">
                      <button
                        type="button"
                        role="tab"
                        aria-selected={selectionTab === "rules"}
                        className={`pb-subtab ${selectionTab === "rules" ? "active" : ""}`}
                        onClick={() => setSelectionTab("rules")}
                      >
                        Правила ({selectedRules.size}/{ruleStats.length})
                      </button>
                      <button
                        type="button"
                        role="tab"
                        aria-selected={selectionTab === "files"}
                        className={`pb-subtab ${selectionTab === "files" ? "active" : ""}`}
                        onClick={() => setSelectionTab("files")}
                      >
                        Файлы ({selectedFiles.size}/{fileStats.length})
                      </button>
                      <button
                        type="button"
                        role="tab"
                        aria-selected={selectionTab === "findings"}
                        className={`pb-subtab ${selectionTab === "findings" ? "active" : ""}`}
                        onClick={() => setSelectionTab("findings")}
                      >
                        Замечания ({selectedFindings.length}/{candidateFindings.length})
                      </button>
                    </div>

                    <div className="pb-subtab-actions">
                      <button
                        type="button"
                        className="pb-text-link"
                        onClick={handleSelectAllCurrentTab}
                      >
                        Все
                      </button>
                      <span className="pb-dot-sep" aria-hidden="true">
                        ·
                      </span>
                      <button
                        type="button"
                        className="pb-text-link"
                        onClick={handleClearCurrentTab}
                      >
                        Сбросить
                      </button>
                    </div>
                  </div>

                  {selectionTab === "rules" && (
                    <>
                      <input
                        type="text"
                        className="field"
                        placeholder="Поиск по коду правила или анализатору..."
                        value={ruleSearch}
                        onChange={(e) => setRuleSearch(e.target.value)}
                        aria-label="Поиск по коду правила"
                      />
                      <div
                        className="pb-checklist-wrap prompt-checklist pb-checklist-rules"
                        role="group"
                        aria-label="Правила для промпта"
                      >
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
                    </>
                  )}

                  {selectionTab === "files" && (
                    <>
                      <input
                        type="text"
                        className="field"
                        placeholder="Поиск по пути файла..."
                        value={fileSearch}
                        onChange={(e) => setFileSearch(e.target.value)}
                        aria-label="Поиск по пути файла"
                      />
                      <div
                        className="pb-checklist-wrap prompt-checklist prompt-checklist-single"
                        role="group"
                        aria-label="Файлы для промпта"
                      >
                        {filteredFileStats.map((item) => (
                          <label key={item.filePath} className="export-rule-item">
                            <input
                              type="checkbox"
                              checked={selectedFiles.has(item.filePath)}
                              onChange={() => toggleFile(item.filePath)}
                            />
                            <span className="mono prompt-file-name" title={item.filePath}>
                              {item.filePath}
                            </span>
                            <span className="export-rule-meta">{item.count}</span>
                          </label>
                        ))}
                        {filteredFileStats.length === 0 && (
                          <div className="empty-state" style={{ padding: 12 }}>
                            Файлы не найдены.
                          </div>
                        )}
                      </div>
                    </>
                  )}

                  {selectionTab === "findings" && (
                    <div
                      className="pb-checklist-wrap prompt-checklist prompt-checklist-single"
                      role="group"
                      aria-label="Конкретные замечания"
                    >
                      {candidateFindings.map((f) => (
                        <label key={f.id} className="export-rule-item">
                          <input
                            type="checkbox"
                            checked={!excludedFindingIds.has(f.id)}
                            onChange={() => toggleFinding(f.id)}
                          />
                          <span className="rule-code">{f.rule}</span>
                          <span className="prompt-finding-text" title={f.message}>
                            {f.filePath}:{f.lineNumber} — {f.message}
                          </span>
                        </label>
                      ))}
                      {candidateFindings.length === 0 && (
                        <div className="empty-state" style={{ padding: 12 }}>
                          Нет замечаний под текущие фильтры.
                        </div>
                      )}
                    </div>
                  )}
                </div>
              )}

              {mainTab === "constraints" && (
                <div className="pb-tab-scroll">
                  <div className="prompt-section">
                    <label className="pb-section-label">Режим работы</label>
                    <div className="pb-segmented" role="group" aria-label="Режим работы">
                      {(
                        [
                          ["fix", "Исправить код"],
                          ["planFirst", "Сначала план"],
                          ["auditOnly", "Только аудит"]
                        ] as [PromptMode, string][]
                      ).map(([mode, label]) => (
                        <button
                          key={mode}
                          type="button"
                          className={`pb-segmented-btn ${config.mode === mode ? "active" : ""}`}
                          onClick={() => updateConfig({ mode })}
                        >
                          {label}
                        </button>
                      ))}
                    </div>
                  </div>

                  <div className="prompt-section">
                    <label className="pb-section-label">Область файлов</label>
                    <div className="pb-segmented" role="group" aria-label="Область файлов">
                      {(
                        [
                          ["strictFiles", "Только выбранные"],
                          ["filesAndTests", "Файлы + тесты"],
                          ["free", "Весь проект"]
                        ] as [PromptFileScope, string][]
                      ).map(([scope, label]) => (
                        <button
                          key={scope}
                          type="button"
                          className={`pb-segmented-btn ${config.fileScope === scope ? "active" : ""}`}
                          onClick={() => updateConfig({ fileScope: scope })}
                        >
                          {label}
                        </button>
                      ))}
                    </div>
                    <label className="export-check">
                      <input
                        type="checkbox"
                        checked={config.guardrails.forbidMigrationsAndGenerated}
                        onChange={(e) =>
                          updateGuardrail("forbidMigrationsAndGenerated", e.target.checked)
                        }
                      />
                      Не трогать миграции и сгенерированные файлы
                    </label>
                  </div>

                  <div className="prompt-section">
                    <label className="pb-section-label">Git</label>
                    <div className="pb-check-stack">
                      <label className="export-check">
                        <input
                          type="checkbox"
                          checked={config.guardrails.noGitCommit}
                          onChange={(e) => updateGuardrail("noGitCommit", e.target.checked)}
                        />
                        Без git commit
                      </label>
                      <label className="export-check">
                        <input
                          type="checkbox"
                          checked={config.guardrails.noGitPush}
                          onChange={(e) => updateGuardrail("noGitPush", e.target.checked)}
                        />
                        Без git push
                      </label>
                      <label className="export-check">
                        <input
                          type="checkbox"
                          checked={config.guardrails.noGitDestructive}
                          onChange={(e) => updateGuardrail("noGitDestructive", e.target.checked)}
                        />
                        Без stash / restore / reset
                      </label>
                    </div>
                  </div>

                  <div className="prompt-section">
                    <label className="pb-section-label">Качество правок</label>
                    <div className="pb-check-stack">
                      <label className="export-check">
                        <input
                          type="checkbox"
                          checked={config.guardrails.minimalDiff}
                          onChange={(e) => updateGuardrail("minimalDiff", e.target.checked)}
                        />
                        Минимальный diff
                      </label>
                      <label className="export-check">
                        <input
                          type="checkbox"
                          checked={config.guardrails.noSuppressWarnings}
                          onChange={(e) => updateGuardrail("noSuppressWarnings", e.target.checked)}
                        />
                        Без #pragma / SuppressMessage
                      </label>
                      <label className="export-check">
                        <input
                          type="checkbox"
                          checked={config.guardrails.preservePublicApi}
                          onChange={(e) => updateGuardrail("preservePublicApi", e.target.checked)}
                        />
                        Сохранить публичные API
                      </label>
                      <label className="export-check">
                        <input
                          type="checkbox"
                          checked={config.guardrails.allowSkipFalsePositives}
                          onChange={(e) =>
                            updateGuardrail("allowSkipFalsePositives", e.target.checked)
                          }
                        />
                        Пропуск ложных срабатываний с отчётом
                      </label>
                    </div>
                  </div>

                  <div className="prompt-section">
                    <label className="pb-section-label">Верификация</label>
                    <div className="pb-check-stack">
                      <label className="export-check">
                        <input
                          type="checkbox"
                          checked={config.guardrails.runTests}
                          onChange={(e) => updateGuardrail("runTests", e.target.checked)}
                        />
                        Прогнать тесты
                      </label>
                      {config.guardrails.runTests && (
                        <input
                          type="text"
                          className="field pb-test-cmd"
                          value={config.guardrails.testCommand}
                          onChange={(e) => updateGuardrail("testCommand", e.target.value)}
                          aria-label="Команда запуска тестов"
                          placeholder="dotnet test"
                        />
                      )}
                      <label className="export-check">
                        <input
                          type="checkbox"
                          checked={config.guardrails.requireReport}
                          onChange={(e) => updateGuardrail("requireReport", e.target.checked)}
                        />
                        Требовать итоговый отчёт
                      </label>
                    </div>
                  </div>
                </div>
              )}

              {mainTab === "format" && (
                <div className="pb-tab-scroll">
                  <div className="prompt-section">
                    <label className="pb-section-label">Язык промпта</label>
                    <div className="pb-segmented" role="group" aria-label="Язык промпта">
                      {(
                        [
                          ["ru", "Русский"],
                          ["en", "English"]
                        ] as [PromptLanguage, string][]
                      ).map(([lang, label]) => (
                        <button
                          key={lang}
                          type="button"
                          className={`pb-segmented-btn ${config.language === lang ? "active" : ""}`}
                          onClick={() => updateConfig({ language: lang })}
                        >
                          {label}
                        </button>
                      ))}
                    </div>
                  </div>

                  <div className="prompt-section">
                    <label className="pb-section-label">Группировка замечаний</label>
                    <div className="pb-segmented" role="group" aria-label="Группировка замечаний">
                      {(
                        [
                          ["byFile", "По файлам"],
                          ["bySeverity", "По критичности"],
                          ["byRule", "По правилам"]
                        ] as [PromptGrouping, string][]
                      ).map(([grp, label]) => (
                        <button
                          key={grp}
                          type="button"
                          className={`pb-segmented-btn ${config.grouping === grp ? "active" : ""}`}
                          onClick={() => updateConfig({ grouping: grp })}
                        >
                          {label}
                        </button>
                      ))}
                    </div>
                  </div>

                  <div className="prompt-section">
                    <label className="pb-section-label">Детализация</label>
                    <div className="pb-check-stack">
                      <label className="export-check">
                        <input
                          type="checkbox"
                          checked={config.includeRecommendations}
                          onChange={(e) =>
                            updateConfig({ includeRecommendations: e.target.checked })
                          }
                        />
                        Включать рекомендации NetScope
                      </label>
                      <label className="export-check">
                        <input
                          type="checkbox"
                          checked={config.includeDiagnosticCodes}
                          onChange={(e) =>
                            updateConfig({ includeDiagnosticCodes: e.target.checked })
                          }
                        />
                        Включать коды диагностик (CS/IDE)
                      </label>
                    </div>
                  </div>

                  <div className="prompt-section pb-extra-section">
                    <label htmlFor="prompt-extra-instructions" className="pb-section-label">
                      Дополнительные инструкции
                    </label>
                    <textarea
                      id="prompt-extra-instructions"
                      className="field prompt-extra-textarea"
                      rows={5}
                      placeholder="Например: соблюдай стиль логирования Serilog и не меняй DTO."
                      value={config.extraInstructions}
                      onChange={(e) => {
                        const val = e.target.value;
                        updateConfig({ extraInstructions: val });
                        saveExtraInstructions(val);
                      }}
                    />
                  </div>
                </div>
              )}
            </div>

            <div className="prompt-builder-preview">
              <div className="prompt-preview-header">
                <span className="prompt-stats-text">
                  Замечаний: <b>{selectedFindings.length}</b> · Файлов:{" "}
                  <b>{selectedFilesCount}</b> · ~<b>{tokenCount}</b> токенов
                </span>

                {manualOverride !== null && (
                  <div className="prompt-manual-bar">
                    <span className="prompt-manual-badge">Ручная правка</span>
                    <button
                      type="button"
                      className="gh-button compact"
                      onClick={() => setManualOverride(null)}
                    >
                      <RotateCcw size={12} /> Сбросить правки
                    </button>
                  </div>
                )}
              </div>

              {tokenCount > LARGE_PROMPT_TOKEN_THRESHOLD && (
                <div className="prompt-token-warning" role="status">
                  <AlertTriangle size={14} className="pb-warn-icon" />
                  <span className="pb-warn-text">
                    Большой промпт (~{tokenCount} токенов) — для лучшего качества лучше разбить по
                    файлам или выбрать Critical/Error
                  </span>
                  <button
                    type="button"
                    className="gh-button compact"
                    onClick={() => setSelectedSeverities(new Set(["Critical", "Error"]))}
                  >
                    Оставить Critical + Error
                  </button>
                </div>
              )}

              <textarea
                className="field prompt-preview-textarea"
                aria-label="Предпросмотр промпта"
                value={displayedPrompt}
                onChange={(e) => setManualOverride(e.target.value)}
              />
            </div>
          </div>
        )}

        <div className="modal-actions prompt-modal-footer">
          <div className="pb-footer-summary">
            {modeSummaryLabel} · {gitProtected ? "Git защищён" : "Git без ограничений"} ·{" "}
            {testSummaryLabel}
          </div>

          <div className="prompt-footer-right">
            <button type="button" className="gh-button" onClick={onClose}>
              Отмена
            </button>
            <button
              type="button"
              className="gh-button"
              disabled={actionDisabled}
              onClick={() => void handleSaveMarkdown()}
            >
              <Download size={14} /> Сохранить .md
            </button>
            <button
              type="button"
              className="gh-button primary"
              disabled={actionDisabled}
              onClick={() => void handleCopyPrompt()}
            >
              {copied ? <Check size={14} /> : <Copy size={14} />}
              {copied ? "Скопировано" : "Копировать промпт"}
            </button>
          </div>
        </div>
      </div>
    </div>
  );
}
