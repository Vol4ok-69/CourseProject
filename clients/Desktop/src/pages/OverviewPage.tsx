import { Activity, AlertTriangle, ArrowRight, ArrowUpRight, Check, ChevronRight, Clock3, FolderGit2, Github, Plus, ShieldCheck, X } from "lucide-react";
import type { DemoAnalysisItem, DemoProject, Page } from "../types/ui";
import { StatusBadge } from "../components/StatusBadge";

interface OverviewPageProps {
  projects: DemoProject[];
  analyses: DemoAnalysisItem[];
  onProject: (p: DemoProject) => void;
  onNavigate: (p: Page) => void;
  onNew: () => void;
}

export function OverviewPage({
  projects: visibleProjects,
  analyses,
  onProject,
  onNavigate,
  onNew
}: OverviewPageProps) {
  const totalFindings = visibleProjects.reduce((acc, p) => acc + p.findings, 0);
  const totalAnalyses = visibleProjects.reduce((acc, p) => acc + p.analyses, 0);

  return (
    <>
      <div className="home-welcome">
        <div>
          <h1>Добро пожаловать, Ivan</h1>
          <p>Ваше рабочее пространство анализов.</p>
        </div>
        <button className="gh-button primary" onClick={onNew}>
          <Plus size={15} /> Создать проект
        </button>
      </div>
      <div className="home-layout">
        <section className="home-main-column">
          <div className="section-heading">
            <h2>Недавние проекты</h2>
            <button className="link-button" onClick={() => onNavigate("projects")}>
              Все проекты <ArrowRight size={14} />
            </button>
          </div>
          <div className="repository-list">
            {visibleProjects.map((p) => (
              <button className="repository-list-item" key={p.id} onClick={() => onProject(p)}>
                <div className="repo-item-top">
                  <FolderGit2 size={17} />
                  <b>{p.name}</b>
                  <span className="visibility">{p.visibility}</span>
                </div>
                <p>{p.description}</p>
                <div className="repo-item-meta">
                  <span className={`language-dot ${p.language.startsWith("C#") ? "csharp" : "typescript"}`} />
                  <span>{p.language}</span>
                  <span><Activity size={13} />{p.analyses} анализов</span>
                  <span><AlertTriangle size={13} />{p.findings} проблем</span>
                  <span><Clock3 size={13} />{p.updated}</span>
                </div>
              </button>
            ))}
            {visibleProjects.length === 0 && <div className="empty-state">Проекты не найдены.</div>}
          </div>
          <div className="section-heading activity-heading">
            <h2>Недавняя активность</h2>
            <button className="link-button" onClick={() => onNavigate("analyses")}>
              Все анализы <ArrowRight size={14} />
            </button>
          </div>
          <div className="activity-feed">
            {analyses.slice(0, 3).map((a) => (
              <div className="activity-row" key={a.id}>
                <div className={`activity-mark ${a.status.toLowerCase()}`}>
                  {a.status === "Completed" ? <Check size={14} /> : a.status === "Running" ? <Activity size={14} /> : <X size={14} />}
                </div>
                <div>
                  <p><b>Анализ #{a.id}</b> · {a.project}</p>
                  <small>{a.message}</small>
                  <div className="activity-row-meta">
                    <span>{a.date}</span>
                    <StatusBadge value={a.status} />
                  </div>
                </div>
              </div>
            ))}
          </div>
        </section>
        <aside className="home-sidebar">
          <section className="side-card">
            <div className="side-card-heading">
              <h3>Сводка</h3>
              <span>За всё время</span>
            </div>
            <div className="summary-stat"><span>Проекты</span><b>{visibleProjects.length}</b></div>
            <div className="summary-stat"><span>Анализы</span><b>{totalAnalyses}</b></div>
            <div className="summary-stat"><span>Обнаружено проблем</span><b>{totalFindings}</b></div>
            <div className="summary-stat"><span>Критические</span><b className="critical-number">1</b></div>
            <button className="link-button side-link" onClick={() => onNavigate("analyses")}>
              Открыть аналитику <ArrowUpRight size={14} />
            </button>
          </section>
          <section className="side-card">
            <div className="side-card-heading"><h3>Быстрые ссылки</h3></div>
            <button className="quick-link" onClick={() => onNavigate("analyses")}>
              <Activity size={15} /> История анализов <ChevronRight size={14} />
            </button>
            <button className="quick-link" onClick={() => onNavigate("rules")}>
              <ShieldCheck size={15} /> Отключённые правила <ChevronRight size={14} />
            </button>
            <button className="quick-link" onClick={() => onNavigate("account")}>
              <Github size={15} /> Аккаунт и GitHub <ChevronRight size={14} />
            </button>
          </section>
        </aside>
      </div>
    </>
  );
}
