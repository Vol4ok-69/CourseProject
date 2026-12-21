import { Sparkles, X } from "lucide-react";
import { useState } from "react";
import type { AnalysisComparisonDto, AnalysisResultDto, SeverityCountsDto } from "../types/api";
import { formatDateTime, shortCommitHash } from "../utils/format";
import { SeverityBadge } from "./SeverityBadge";

type ComparisonTab = "added" | "resolved" | "unchanged";

interface AnalysisComparisonPanelProps {
  comparison: AnalysisComparisonDto;
  onSelectFinding: (finding: AnalysisResultDto) => void;
  onOpenPromptBuilder: (findings: AnalysisResultDto[]) => void;
  onClose: () => void;
}

function formatDelta(delta: number): string {
  if (delta > 0) return `+${delta}`;
  return String(delta);
}

function formatSeverityBreakdown(counts: SeverityCountsDto): string {
  return `C:${counts.critical} · E:${counts.error} · W:${counts.warning} · I:${counts.info}`;
}

export function AnalysisComparisonPanel({
  comparison,
  onSelectFinding,
  onOpenPromptBuilder,
  onClose
}: AnalysisComparisonPanelProps) {
  const [activeTab, setActiveTab] = useState<ComparisonTab>("added");
  const { baseAnalysis, targetAnalysis, summary, added, resolved, unchanged } = comparison;

  const items: AnalysisResultDto[] =
    activeTab === "added" ? added : activeTab === "resolved" ? resolved : unchanged;

  const addedTone = summary.addedCount > 0 ? "is-bad" : "is-muted";
  const resolvedTone = summary.resolvedCount > 0 ? "is-good" : "is-muted";
  const deltaTone =
    summary.netDelta > 0 ? "is-bad" : summary.netDelta < 0 ? "is-good" : "is-muted";

  const emptyMessage =
    activeTab === "added"
      ? "Новых замечаний не обнаружено."
      : activeTab === "resolved"
        ? "Исправленных замечаний нет."
        : "Оставшихся замечаний нет.";

  return (
    <section className="standard-panel compare-panel" aria-label="Сравнение отчётов">
      <div className="repo-panel-heading compare-panel-head">
        <div className="compare-head-info">
          <h2>Сравнение отчётов</h2>
          <p className="compare-route">
            <span>
              #{baseAnalysis.id} (<code className="mono">{shortCommitHash(baseAnalysis.commitHash)}</code>
              {baseAnalysis.completedAt ? `, ${formatDateTime(baseAnalysis.completedAt)}` : ""})
            </span>
            <span className="compare-route-arrow">→</span>
            <span>
              #{targetAnalysis.id} (<code className="mono">{shortCommitHash(targetAnalysis.commitHash)}</code>
              {targetAnalysis.completedAt ? `, ${formatDateTime(targetAnalysis.completedAt)}` : ""})
            </span>
          </p>
        </div>

        <div className="compare-head-actions">
          {added.length > 0 && (
            <button
              type="button"
              className="gh-button compact primary"
              onClick={() => onOpenPromptBuilder(added)}
            >
              <Sparkles size={12} /> Собрать промпт по новым ({added.length})
            </button>
          )}
          <button
            type="button"
            className="header-icon"
            onClick={onClose}
            aria-label="Закрыть сравнение"
            title="Закрыть сравнение"
          >
            <X size={16} />
          </button>
        </div>
      </div>

      <div className="compare-metrics">
        <div className="compare-metric-card">
          <span className="compare-metric-label">Новые</span>
          <strong className={`compare-metric-value ${addedTone}`}>+{summary.addedCount}</strong>
          <small className="compare-metric-sub">{formatSeverityBreakdown(summary.addedBySeverity)}</small>
        </div>
        <div className="compare-metric-card">
          <span className="compare-metric-label">Исправленные</span>
          <strong className={`compare-metric-value ${resolvedTone}`}>-{summary.resolvedCount}</strong>
          <small className="compare-metric-sub">{formatSeverityBreakdown(summary.resolvedBySeverity)}</small>
        </div>
        <div className="compare-metric-card">
          <span className="compare-metric-label">Оставшиеся</span>
          <strong className="compare-metric-value">={summary.unchangedCount}</strong>
          <small className="compare-metric-sub">{formatSeverityBreakdown(summary.unchangedBySeverity)}</small>
        </div>
        <div className="compare-metric-card">
          <span className="compare-metric-label">Итог (дельта)</span>
          <strong className={`compare-metric-value ${deltaTone}`}>{formatDelta(summary.netDelta)}</strong>
          <small className="compare-metric-sub">
            было {summary.baseTotalCount} → стало {summary.targetTotalCount}
          </small>
        </div>
      </div>

      <div className="compare-tabs-bar">
        <div className="compare-segmented" role="tablist" aria-label="Категории сравнения">
          <button
            type="button"
            role="tab"
            aria-selected={activeTab === "added"}
            className={`compare-seg-btn ${activeTab === "added" ? "active" : ""}`}
            onClick={() => setActiveTab("added")}
          >
            Новые ({summary.addedCount})
          </button>
          <button
            type="button"
            role="tab"
            aria-selected={activeTab === "resolved"}
            className={`compare-seg-btn ${activeTab === "resolved" ? "active" : ""}`}
            onClick={() => setActiveTab("resolved")}
          >
            Исправленные ({summary.resolvedCount})
          </button>
          <button
            type="button"
            role="tab"
            aria-selected={activeTab === "unchanged"}
            className={`compare-seg-btn ${activeTab === "unchanged" ? "active" : ""}`}
            onClick={() => setActiveTab("unchanged")}
          >
            Оставшиеся ({summary.unchangedCount})
          </button>
        </div>
      </div>

      {items.length === 0 ? (
        <div className="empty-state">{emptyMessage}</div>
      ) : (
        <div className="finding-list compare-findings-scroll">
          {items.map((finding) => (
            <button
              type="button"
              key={`${activeTab}-${finding.id}`}
              className="finding-row compare-finding-row"
              onClick={() => onSelectFinding(finding)}
            >
              <SeverityBadge value={finding.severity} />
              <code className="compare-finding-rule mono">{finding.rule}</code>
              <span
                className="compare-finding-location mono"
                title={`${finding.filePath}:${finding.lineNumber}`}
              >
                {finding.filePath}:{finding.lineNumber}
              </span>
              <span className="compare-finding-msg">{finding.message}</span>
            </button>
          ))}
        </div>
      )}
    </section>
  );
}
