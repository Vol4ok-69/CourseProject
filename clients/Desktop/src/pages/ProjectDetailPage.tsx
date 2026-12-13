import { Activity, ArrowLeft, ChevronRight, FolderGit2, GitBranch, GitCommitHorizontal, LockKeyhole, ShieldCheck, Zap } from "lucide-react";
import { useState } from "react";
import { SeverityBadge } from "../components/SeverityBadge";
import { StatusBadge } from "../components/StatusBadge";
import { initialFindings, rulesCatalog } from "../data/mockData";
import type { DemoAnalysisItem, DemoFinding, DemoProject, ProjectTab } from "../types/ui";

interface ProjectDetailPageProps {
  project: DemoProject;
  projectTab: ProjectTab;
  analyses: DemoAnalysisItem[];
  disabledIds: string[];
  onBack: () => void;
  onTabChange: (tab: ProjectTab) => void;
  onRunAnalysis: () => void;
  onFinding: (finding: DemoFinding) => void;
  onToggleRule: (ruleId: string) => void;
  onToast: (message: string) => void;
}

export function ProjectDetailPage({
  project,
  projectTab,
  analyses,
  disabledIds,
  onBack,
  onTabChange,
  onRunAnalysis,
  onFinding,
  onToggleRule,
  onToast
}: ProjectDetailPageProps) {
  return (
    <>
      <div className="repo-heading">
        <div className="repo-title-line">
          <div className="repo-avatar"><FolderGit2 size={20} /></div>
          <div className="repo-title">
            <div className="repo-breadcrumb">
              <button onClick={onBack}>Проекты</button>
              <span>/</span>
              <h1>{project.name}</h1>
              <span className="visibility">
                {project.visibility === "Private" ? <LockKeyhole size={12} /> : null}
                {project.visibility}
              </span>
            </div>
            <p>{project.description}</p>
          </div>
        </div>
        <div className="repo-actions">
          <button className="gh-button" onClick={onBack}>
            <ArrowLeft size={14} /> Все проекты
          </button>
          <button className="gh-button" onClick={() => onToast("Демо-режим: синхронизация проекта с GitHub будет доступна после подключения API.")}>
            <GitCommitHorizontal size={14} /> Синхронизировать
          </button>
          <button className="gh-button primary" onClick={onRunAnalysis}>
            <Zap size={14} /> Запустить анализ
          </button>
        </div>
      </div>
      <nav className="repo-tabs">
        {([
          { id: "analyses", label: "Анализы", icon: Activity },
          { id: "commits", label: "Коммиты", icon: GitCommitHorizontal },
          { id: "rules", label: "Правила", icon: ShieldCheck }
        ] as const).map((t) => {
          const Icon = t.icon;
          return (
            <button
              key={t.id}
              className={projectTab === t.id ? "active" : ""}
              onClick={() => onTabChange(t.id)}
            >
              <Icon size={16} />
              {t.label}
              {t.id === "analyses" && <span className="tab-count">{project.analyses}</span>}
            </button>
          );
        })}
      </nav>
      <div className="repo-content">
        {projectTab === "analyses" && (
          <ProjectAnalysesTab
            project={project}
            analyses={analyses}
            onRunAnalysis={onRunAnalysis}
            onFinding={onFinding}
          />
        )}
        {projectTab === "commits" && (
          <ProjectCommitsTab project={project} analyses={analyses} onToast={onToast} />
        )}
        {projectTab === "rules" && (
          <ProjectRulesTab
            project={project}
            disabledIds={disabledIds}
            onToggleRule={onToggleRule}
          />
        )}
      </div>
    </>
  );
}

function ProjectAnalysesTab({
  project,
  analyses,
  onRunAnalysis,
  onFinding
}: {
  project: DemoProject;
  analyses: DemoAnalysisItem[];
  onRunAnalysis: () => void;
  onFinding: (f: DemoFinding) => void;
}) {
  const [severityFilter, setSeverityFilter] = useState<string>("All");
  const projectAnalyses = analyses.filter((a) => a.project === project.name);
  const projectFindings = initialFindings.filter(
    (f) => f.project === project.name && (severityFilter === "All" || f.severity === severityFilter)
  );

  return (
    <section className="repo-panel">
      <div className="repo-panel-heading">
        <div>
          <h2>Анализы</h2>
          <p>Запуски статического анализа для {project.name}</p>
        </div>
        <button className="gh-button primary" onClick={onRunAnalysis}>
          <Zap size={14} /> Запустить анализ
        </button>
      </div>
      <div className="analysis-list">
        {projectAnalyses.map((a) => (
          <div className="analysis-list-row" key={a.id}>
            <div className="analysis-id">#{a.id}</div>
            <div className="analysis-list-main">
              <b>{a.message}</b>
              <small><code>{a.commit}</code> · {a.date} · {a.duration}</small>
            </div>
            <span className="analysis-findings">{a.findings} проблем</span>
            <StatusBadge value={a.status} />
          </div>
        ))}
        {projectAnalyses.length === 0 && (
          <div className="empty-state">Для этого проекта ещё не запускались анализы.</div>
        )}
      </div>
      <div className="repo-panel-heading findings-heading">
        <div>
          <h2>Обнаружения</h2>
          <p>Замечания, найденные анализатором</p>
        </div>
        <div style={{ display: "flex", gap: 6, flexWrap: "wrap" }}>
          {(["All", "Critical", "Error", "Warning", "Info"] as const).map((sev) => (
            <button
              key={sev}
              className={`filter-pill ${severityFilter === sev ? "active" : ""}`}
              onClick={() => setSeverityFilter(sev)}
            >
              {sev === "All" ? "Все" : sev}
            </button>
          ))}
        </div>
      </div>
      <div className="finding-list">
        {projectFindings.map((f) => (
          <button className="finding-row" key={f.id} onClick={() => onFinding(f)}>
            <SeverityBadge value={f.severity} />
            <div>
              <b>{f.title}</b>
              <small>{f.rule} · {f.file}:{f.line}</small>
            </div>
            <ChevronRight size={15} />
          </button>
        ))}
        {projectFindings.length === 0 && (
          <div className="empty-state">Обнаружений с выбранным уровнем критичности нет.</div>
        )}
      </div>
    </section>
  );
}

function ProjectCommitsTab({
  project,
  analyses,
  onToast
}: {
  project: DemoProject;
  analyses: DemoAnalysisItem[];
  onToast: (m: string) => void;
}) {
  const projectCommits = analyses.filter((a) => a.project === project.name);
  const items = projectCommits.length > 0 ? projectCommits : analyses.slice(0, 3);

  return (
    <section className="repo-panel">
      <div className="repo-panel-heading">
        <div>
          <h2>История коммитов</h2>
          <p>Изменения в ветке <b>{project.branch}</b></p>
        </div>
        <span className="branch-selector">
          <GitBranch size={14} />{project.branch}
        </span>
      </div>
      <div className="commit-list">
        {items.map((a) => (
          <div className="commit-list-row" key={a.id}>
            <div className="commit-graph"><span /></div>
            <div className="commit-list-message">
              <b>{a.message}</b>
              <small>Ivan Kizim · {a.date}</small>
            </div>
            <code>{a.commit}</code>
            <button
              className="gh-button compact"
              onClick={() => onToast(`Демо-режим: просмотр коммита ${a.commit} будет доступен после подключения API.`)}
            >
              Просмотр
            </button>
          </div>
        ))}
      </div>
    </section>
  );
}

function ProjectRulesTab({
  project,
  disabledIds,
  onToggleRule
}: {
  project: DemoProject;
  disabledIds: string[];
  onToggleRule: (ruleId: string) => void;
}) {
  return (
    <section className="repo-panel">
      <div className="repo-panel-heading">
        <div>
          <h2>Правила проекта {project.name}</h2>
          <p>По умолчанию все правила включены. Отключение применяется только к этому проекту.</p>
        </div>
        <span className="demo-badge">Отключено: {disabledIds.length}</span>
      </div>
      <div className="table-head rules-table">
        <span>ИДЕНТИФИКАТОР</span>
        <span>НАЗВАНИЕ</span>
        <span>АНАЛИЗАТОР</span>
        <span>УРОВЕНЬ</span>
        <span>АКТИВНО</span>
      </div>
      {rulesCatalog.map((r) => {
        const isEnabled = !disabledIds.includes(r.id);
        return (
          <div className="table-line rules-table" key={r.id}>
            <code>{r.id}</code>
            <b>{r.name}</b>
            <span>{r.analyzer}</span>
            <SeverityBadge value={r.severity} />
            <button
              className={`switch ${isEnabled ? "on" : ""}`}
              onClick={() => onToggleRule(r.id)}
              aria-label={`Переключить ${r.id} для ${project.name}`}
            >
              <i />
            </button>
          </div>
        );
      })}
    </section>
  );
}
