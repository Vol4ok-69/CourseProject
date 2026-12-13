import { Activity, AlertTriangle, Clock3, FolderGit2, GitBranch, Plus, Search } from "lucide-react";
import { useMemo, useState } from "react";
import { PageHeader } from "../components/PageHeader";
import { StatusBadge } from "../components/StatusBadge";
import type { DemoProject } from "../types/ui";

interface ProjectsPageProps {
  projects: DemoProject[];
  query: string;
  onQueryChange: (v: string) => void;
  onSelect: (p: DemoProject) => void;
  onNew: () => void;
}

export function ProjectsPage({
  projects,
  query,
  onQueryChange,
  onSelect,
  onNew
}: ProjectsPageProps) {
  const [statusFilter, setStatusFilter] = useState<string>("All");
  const visible = useMemo(
    () => projects.filter((p) => statusFilter === "All" || p.status === statusFilter),
    [projects, statusFilter]
  );

  return (
    <>
      <PageHeader
        title="Проекты"
        description="Список подключённых проектов и переход к их анализам, коммитам и правилам."
        action={
          <button className="gh-button primary" onClick={onNew}>
            <Plus size={14} /> Создать проект
          </button>
        }
      />
      <div className="projects-toolbar">
        <div className="projects-search">
          <Search size={15} />
          <input
            value={query}
            onChange={(e) => onQueryChange(e.target.value)}
            placeholder="Фильтр по названию или описанию проекта…"
          />
        </div>
        <div style={{ display: "flex", gap: 6, flexWrap: "wrap" }}>
          {(["All", "Completed", "Running", "Failed"] as const).map((st) => (
            <button
              key={st}
              className={`filter-pill ${statusFilter === st ? "active" : ""}`}
              onClick={() => setStatusFilter(st)}
            >
              {st === "All" ? "Все" : st === "Completed" ? "Завершён" : st === "Running" ? "Выполняется" : "Ошибка"}
            </button>
          ))}
        </div>
      </div>
      <div className="repository-list">
        {visible.map((p) => (
          <button className="repository-list-item" key={p.id} onClick={() => onSelect(p)}>
            <div className="repo-item-top">
              <FolderGit2 size={17} />
              <b>{p.name}</b>
              <span className="visibility">{p.visibility}</span>
              <span style={{ marginLeft: "auto" }}><StatusBadge value={p.status} /></span>
            </div>
            <p>{p.description}</p>
            <div className="repo-item-meta">
              <span className={`language-dot ${p.language.startsWith("C#") ? "csharp" : "typescript"}`} />
              <span>{p.language}</span>
              <span><GitBranch size={13} />{p.branch}</span>
              <span><Activity size={13} />{p.analyses} анализов</span>
              <span><AlertTriangle size={13} />{p.findings} проблем</span>
              <span><Clock3 size={13} />{p.updated}</span>
            </div>
          </button>
        ))}
        {visible.length === 0 && (
          <div className="empty-state">
            Проекты по заданным условиям не найдены.
          </div>
        )}
      </div>
    </>
  );
}
