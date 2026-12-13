import { FolderGit2, Settings, X } from "lucide-react";
import { useMemo, useState } from "react";
import { PageHeader } from "../components/PageHeader";
import { SeverityBadge } from "../components/SeverityBadge";
import { rulesCatalog } from "../data/mockData";
import type { DemoProject } from "../types/ui";

interface RulesPageProps {
  projects: DemoProject[];
  disabledRulesByProject: Record<number, string[]>;
  onToggleRule: (projectId: number, ruleId: string) => void;
  onToast: (m: string) => void;
}

export function RulesPage({
  projects,
  disabledRulesByProject,
  onToggleRule,
  onToast
}: RulesPageProps) {
  const [configuring, setConfiguring] = useState(false);
  const [targetProjectId, setTargetProjectId] = useState<number>(projects[0]?.id ?? 1);

  const groups = useMemo(() => {
    return projects
      .map((project) => {
        const disabledIds = disabledRulesByProject[project.id] ?? [];
        const disabledRules = rulesCatalog.filter((r) => disabledIds.includes(r.id));
        return { project, disabledRules };
      })
      .filter((g) => g.disabledRules.length > 0);
  }, [projects, disabledRulesByProject]);

  const modalDisabledIds = disabledRulesByProject[targetProjectId] ?? [];

  return (
    <>
      <PageHeader
        title="Правила"
        description="Отключённые правила, сгруппированные по проектам. По умолчанию все правила включены."
        action={
          <button className="gh-button primary" onClick={() => setConfiguring(true)}>
            <Settings size={14} /> Настроить правила
          </button>
        }
      />

      {groups.length === 0 ? (
        <div className="standard-panel">
          <div className="empty-state">
            Во всех проектах все правила включены. Отключённых правил нет.
          </div>
        </div>
      ) : (
        <div className="rules-groups">
          {groups.map(({ project, disabledRules }) => (
            <section className="rules-group" key={project.id}>
              <div className="rules-group-head">
                <div className="rules-group-title">
                  <FolderGit2 size={16} />
                  <span>{project.name}</span>
                </div>
                <span className="rules-group-count">Отключено правил: {disabledRules.length}</span>
              </div>
              {disabledRules.map((rule) => (
                <div className="disabled-rule-row" key={`${project.id}-${rule.id}`}>
                  <code>{rule.id}</code>
                  <b>{rule.name}</b>
                  <span>{rule.analyzer}</span>
                  <SeverityBadge value={rule.severity} />
                  <button
                    className="gh-button compact"
                    onClick={() => {
                      onToggleRule(project.id, rule.id);
                      onToast(`Правило ${rule.id} включено для проекта ${project.name}.`);
                    }}
                  >
                    Включить
                  </button>
                </div>
              ))}
            </section>
          ))}
        </div>
      )}

      {configuring && (
        <div className="modal-backdrop" onMouseDown={() => setConfiguring(false)}>
          <div className="modal" onMouseDown={(e) => e.stopPropagation()}>
            <div className="modal-head">
              <div>
                <span className="eyebrow">НАСТРОЙКА ПРАВИЛ</span>
                <h2>Правила проекта</h2>
              </div>
              <button className="header-icon" onClick={() => setConfiguring(false)}><X size={18} /></button>
            </div>
            <label>
              Выберите проект
              <select
                className="select-field"
                style={{ width: "100%", marginTop: 6 }}
                value={targetProjectId}
                onChange={(e) => setTargetProjectId(Number(e.target.value))}
              >
                {projects.map((p) => (
                  <option key={p.id} value={p.id}>{p.name}</option>
                ))}
              </select>
            </label>
            <div className="modal-list">
              {rulesCatalog.map((r) => {
                const isEnabled = !modalDisabledIds.includes(r.id);
                return (
                  <div className="modal-list-row" key={r.id}>
                    <div>
                      <b>{r.id} · {r.name}</b>
                      <small>{r.analyzer} · {r.severity}</small>
                    </div>
                    <button
                      className={`switch ${isEnabled ? "on" : ""}`}
                      onClick={() => onToggleRule(targetProjectId, r.id)}
                      aria-label={`Переключить ${r.id}`}
                    >
                      <i />
                    </button>
                  </div>
                );
              })}
            </div>
            <div className="modal-actions">
              <button className="gh-button primary" onClick={() => setConfiguring(false)}>Готово</button>
            </div>
          </div>
        </div>
      )}
    </>
  );
}
