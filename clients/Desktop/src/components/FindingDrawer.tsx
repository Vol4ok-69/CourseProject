import { FileCode2, X } from "lucide-react";
import type { DemoFinding } from "../types/ui";
import { SeverityBadge } from "./SeverityBadge";

interface FindingDrawerProps {
  finding: DemoFinding;
  onClose: () => void;
  onOpenLocation: () => void;
}

export function FindingDrawer({ finding, onClose, onOpenLocation }: FindingDrawerProps) {
  return (
    <div className="drawer-backdrop" onMouseDown={onClose}>
      <aside className="finding-drawer" onMouseDown={(e) => e.stopPropagation()}>
        <div className="drawer-head">
          <span className="eyebrow">РЕЗУЛЬТАТ АНАЛИЗА · {finding.id}</span>
          <button className="header-icon" onClick={onClose}><X size={18} /></button>
        </div>
        <div className="drawer-title">
          <SeverityBadge value={finding.severity} />
          <h2>{finding.title}</h2>
          <p>{finding.description}</p>
        </div>
        <div className="detail-block">
          <label>ПРАВИЛО</label>
          <b>{finding.rule}</b>
          <small>{finding.analyzer} Analyzer</small>
        </div>
        <div className="detail-block">
          <label>РАСПОЛОЖЕНИЕ</label>
          <b className="mono">{finding.file}</b>
          <small>Строка {finding.line} · Проект {finding.project}</small>
        </div>
        <div className="detail-block">
          <label>РЕКОМЕНДАЦИЯ</label>
          <p>Проверьте участок кода и устраните причину обнаружения в соответствии с рекомендациями правила.</p>
        </div>
        <button className="gh-button primary full" onClick={onOpenLocation}>
          <FileCode2 size={15} /> Открыть расположение
        </button>
      </aside>
    </div>
  );
}
