import { FileCode2, X } from "lucide-react";
import type { AnalysisResultDto } from "../types/api";
import { SeverityBadge } from "./SeverityBadge";

interface FindingDrawerProps {
  finding: AnalysisResultDto;
  projectName?: string;
  onClose: () => void;
  onOpenLocation: () => void;
}

export function FindingDrawer({
  finding,
  projectName,
  onClose,
  onOpenLocation
}: FindingDrawerProps) {
  return (
    <div className="drawer-backdrop" onMouseDown={onClose}>
      <aside className="finding-drawer" onMouseDown={(e) => e.stopPropagation()}>
        <div className="drawer-head">
          <span className="eyebrow">РЕЗУЛЬТАТ АНАЛИЗА · #{finding.id}</span>
          <button type="button" className="header-icon" onClick={onClose} aria-label="Закрыть">
            <X size={18} />
          </button>
        </div>
        <div className="drawer-title">
          <SeverityBadge value={finding.severity} />
          <h2>{finding.rule}</h2>
          <p>{finding.message}</p>
        </div>
        <div className="detail-block">
          <label>ПРАВИЛО</label>
          <b>{finding.rule}</b>
          <small>{finding.analyzerType} Analyzer</small>
        </div>
        <div className="detail-block">
          <label>РАСПОЛОЖЕНИЕ</label>
          <b className="mono">{finding.filePath}</b>
          <small>
            Строка {finding.lineNumber}
            {projectName ? ` · Проект ${projectName}` : ""}
          </small>
        </div>
        <div className="detail-block">
          <label>РЕКОМЕНДАЦИЯ</label>
          <p>
            {finding.recommendation ||
              "Проверьте участок кода и устраните причину обнаружения в соответствии с рекомендациями правила."}
          </p>
        </div>
        <button type="button" className="gh-button primary full" onClick={onOpenLocation}>
          <FileCode2 size={15} /> Открыть на GitHub
        </button>
      </aside>
    </div>
  );
}
