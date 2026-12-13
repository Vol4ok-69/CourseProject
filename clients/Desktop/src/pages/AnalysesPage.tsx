import { ChevronRight, Filter, Plus } from "lucide-react";
import { useMemo, useState } from "react";
import { PageHeader } from "../components/PageHeader";
import { SeverityBadge } from "../components/SeverityBadge";
import { StatusBadge } from "../components/StatusBadge";
import { initialFindings } from "../data/mockData";
import type { DemoAnalysisItem, DemoFinding, DemoProject } from "../types/ui";

interface AnalysesPageProps {
  analyses: DemoAnalysisItem[];
  projects: DemoProject[];
  onRunAnalysis: (p: DemoProject) => void;
  onFinding: (f: DemoFinding) => void;
}

export function AnalysesPage({
  analyses,
  projects,
  onRunAnalysis,
  onFinding
}: AnalysesPageProps) {
  const [active, setActive] = useState<number>(analyses[0]?.id ?? 284);
  const [statusFilter, setStatusFilter] = useState<string>("All");
  const [showFilter, setShowFilter] = useState(false);

  const filtered = useMemo(
    () => analyses.filter((a) => statusFilter === "All" || a.status === statusFilter),
    [analyses, statusFilter]
  );

  const current = filtered.find((a) => a.id === active) ?? filtered[0] ?? null;
  const currentFindings = current
    ? initialFindings.filter((f) => f.analysisId === current.id || f.project === current.project)
    : [];

  return (
    <>
      <PageHeader
        title="Анализы"
        description="История запусков и результаты статического анализа."
        action={
          <button
            className="gh-button primary"
            onClick={() => onRunAnalysis(projects[0])}
          >
            <Plus size={14} /> Новый анализ
          </button>
        }
      />
      <div className="standard-panel">
        <div className="panel-toolbar">
          <div>
            <b>История запусков</b>
            <small>Все проекты вашего пространства</small>
          </div>
          <button className="gh-button" onClick={() => setShowFilter((v) => !v)}>
            <Filter size={14} /> Фильтр
          </button>
        </div>
        {showFilter && (
          <div className="filter-bar">
            {(["All", "Completed", "Running", "Failed"] as const).map((st) => (
              <button
                key={st}
                className={`filter-pill ${statusFilter === st ? "active" : ""}`}
                onClick={() => setStatusFilter(st)}
              >
                {st === "All" ? "Все статусы" : st === "Completed" ? "Завершён" : st === "Running" ? "Выполняется" : "Ошибка"}
              </button>
            ))}
          </div>
        )}
        <div className="table-head analysis-table">
          <span>АНАЛИЗ</span>
          <span>КОММИТ</span>
          <span>ДАТА</span>
          <span>РЕЗУЛЬТАТ</span>
          <span>СТАТУС</span>
        </div>
        {filtered.map((a) => (
          <button
            className={`table-line analysis-table ${current?.id === a.id ? "selected" : ""}`}
            key={a.id}
            onClick={() => setActive(a.id)}
          >
            <span>
              <b>#{a.id} · {a.project}</b>
              <small>{a.message}</small>
            </span>
            <code>{a.commit}</code>
            <span>{a.date}</span>
            <span>{a.findings} проблем</span>
            <StatusBadge value={a.status} />
          </button>
        ))}
        {filtered.length === 0 && <div className="empty-state">Анализы с выбранным статусом не найдены.</div>}
      </div>

      {current && (
        <div className="standard-panel selected-analysis">
          <div className="panel-toolbar">
            <div>
              <b>Анализ #{current.id} · {current.project}</b>
              <small>{current.message}</small>
            </div>
            <StatusBadge value={current.status} />
          </div>
          <div className="finding-list">
            {currentFindings.map((f) => (
              <button className="finding-row" key={f.id} onClick={() => onFinding(f)}>
                <SeverityBadge value={f.severity} />
                <div>
                  <b>{f.title}</b>
                  <small>{f.rule} · {f.file}:{f.line}</small>
                </div>
                <ChevronRight size={15} />
              </button>
            ))}
            {currentFindings.length === 0 && (
              <div className="empty-state">Для выбранного анализа проблем не обнаружено.</div>
            )}
          </div>
        </div>
      )}
    </>
  );
}
