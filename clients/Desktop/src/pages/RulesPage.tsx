import { AlertCircle, FolderGit2, Loader2, RefreshCw, Settings, X } from "lucide-react";
import { useCallback, useEffect, useMemo, useState } from "react";
import { formatApiError } from "../api/errors";
import { listProjects } from "../api/projectsApi";
import { listProjectRules, updateProjectRule } from "../api/rulesApi";
import { PageHeader } from "../components/PageHeader";
import { RuleConfigModal } from "../components/RuleConfigModal";
import { SeverityBadge } from "../components/SeverityBadge";
import type { ProjectDto, ProjectRuleDto } from "../types/api";

interface RulesPageProps {
  isAdmin: boolean;
  onOpenProject: (projectId: number) => void;
  onToast: (message: string) => void;
}

const PROJECTS_FETCH_PAGE_SIZE = 100;

async function fetchAllProjects(all: boolean): Promise<ProjectDto[]> {
  const collected: ProjectDto[] = [];
  let page = 1;
  while (true) {
    const response = await listProjects({
      all,
      page,
      pageSize: PROJECTS_FETCH_PAGE_SIZE
    });
    collected.push(...response.items);
    if (collected.length >= response.totalCount || response.items.length === 0) {
      break;
    }
    page += 1;
  }
  return collected;
}

export function RulesPage({ isAdmin, onOpenProject, onToast }: RulesPageProps) {
  const [showAll, setShowAll] = useState(false);
  const [projects, setProjects] = useState<ProjectDto[]>([]);
  const [rulesByProject, setRulesByProject] = useState<Record<number, ProjectRuleDto[]>>({});
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [togglingKey, setTogglingKey] = useState<string | null>(null);

  const [configuring, setConfiguring] = useState(false);
  const [targetProjectId, setTargetProjectId] = useState<number | null>(null);
  const [editingRule, setEditingRule] = useState<{ project: ProjectDto; rule: ProjectRuleDto } | null>(null);

  const loadData = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const loadedProjects = await fetchAllProjects(isAdmin && showAll);
      setProjects(loadedProjects);

      const entries = await Promise.all(
        loadedProjects.map(async (project) => {
          const rules = await listProjectRules(String(project.id));
          return [project.id, rules] as const;
        })
      );

      const map: Record<number, ProjectRuleDto[]> = {};
      for (const [projectId, rules] of entries) {
        map[projectId] = rules;
      }
      setRulesByProject(map);

      setTargetProjectId((prev) => {
        if (prev !== null && loadedProjects.some((p) => p.id === prev)) {
          return prev;
        }
        return loadedProjects[0]?.id ?? null;
      });
    } catch (err) {
      setError(formatApiError(err));
    } finally {
      setLoading(false);
    }
  }, [isAdmin, showAll]);

  useEffect(() => {
    void loadData();
  }, [loadData]);

  const handleToggleRule = async (project: ProjectDto, rule: ProjectRuleDto, nextEnabled: boolean) => {
    const key = `${project.id}:${rule.id}`;
    if (togglingKey !== null) {
      return;
    }

    const previousEnabled = rule.isEnabled;
    setTogglingKey(key);
    setRulesByProject((prev) => ({
      ...prev,
      [project.id]: (prev[project.id] ?? []).map((item) =>
        item.id === rule.id ? { ...item, isEnabled: nextEnabled } : item
      )
    }));

    try {
      const updated = await updateProjectRule(String(project.id), rule.id, {
        isEnabled: nextEnabled
      });
      setRulesByProject((prev) => ({
        ...prev,
        [project.id]: (prev[project.id] ?? []).map((item) =>
          item.id === rule.id ? updated : item
        )
      }));
      onToast(
        `Правило ${updated.code} ${updated.isEnabled ? "включено" : "отключено"} для проекта «${project.name}».`
      );
    } catch (err) {
      setRulesByProject((prev) => ({
        ...prev,
        [project.id]: (prev[project.id] ?? []).map((item) =>
          item.id === rule.id ? { ...item, isEnabled: previousEnabled } : item
        )
      }));
      onToast(formatApiError(err));
    } finally {
      setTogglingKey(null);
    }
  };

  const groups = useMemo(() => {
    return projects
      .map((project) => {
        const disabledRules = (rulesByProject[project.id] ?? []).filter((r) => !r.isEnabled);
        return { project, disabledRules };
      })
      .filter((g) => g.disabledRules.length > 0);
  }, [projects, rulesByProject]);

  const targetProject = projects.find((p) => p.id === targetProjectId) ?? null;
  const targetRules = targetProject ? rulesByProject[targetProject.id] ?? [] : [];

  return (
    <>
      <PageHeader
        title="Правила"
        description="Отключённые правила, сгруппированные по проектам. По умолчанию все правила включены."
        action={
          <div className="welcome-actions">
            {isAdmin && (
              <div className="scope-toggle" role="group" aria-label="Область просмотра">
                <button
                  type="button"
                  className={`filter-pill ${!showAll ? "active" : ""}`}
                  onClick={() => setShowAll(false)}
                >
                  Только мои
                </button>
                <button
                  type="button"
                  className={`filter-pill ${showAll ? "active" : ""}`}
                  onClick={() => setShowAll(true)}
                >
                  Все
                </button>
              </div>
            )}
            <button
              type="button"
              className="gh-button"
              onClick={() => void loadData()}
              disabled={loading}
            >
              <RefreshCw size={14} className={loading ? "spin" : ""} /> Обновить
            </button>
            <button
              type="button"
              className="gh-button primary"
              onClick={() => setConfiguring(true)}
              disabled={projects.length === 0}
            >
              <Settings size={14} /> Настроить правила
            </button>
          </div>
        }
      />

      {error && (
        <div className="alert-error" role="alert" style={{ marginBottom: 14 }}>
          <AlertCircle size={16} />
          <span>{error}</span>
        </div>
      )}

      {loading && projects.length === 0 ? (
        <div className="loading-panel">
          <Loader2 size={18} className="spin" />
          <span>Загрузка правил проектов…</span>
        </div>
      ) : groups.length === 0 ? (
        <div className="standard-panel">
          <div className="empty-state">
            {projects.length === 0
              ? "Проектов пока нет. Создайте проект, чтобы настроить правила анализа."
              : "Во всех проектах все правила включены. Отключённых правил нет."}
          </div>
        </div>
      ) : (
        <div className="rules-groups">
          {groups.map(({ project, disabledRules }) => (
            <section className="rules-group" key={project.id}>
              <div className="rules-group-head">
                <button
                  type="button"
                  className="rules-group-title inline-link"
                  onClick={() => onOpenProject(project.id)}
                >
                  <FolderGit2 size={16} />
                  <span>{project.name}</span>
                </button>
                <span className="rules-group-count">Отключено правил: {disabledRules.length}</span>
              </div>
              {disabledRules.map((rule) => {
                const isBusy = togglingKey === `${project.id}:${rule.id}`;
                return (
                  <div className="disabled-rule-row" key={`${project.id}-${rule.id}`}>
                    <code className="rule-code">{rule.code}</code>
                    <div className="rule-title-cell">
                      <div className="rule-name-row">
                        <b>{rule.name}</b>
                        {!rule.isActive && (
                          <span className="inactive-rule-badge" title="Правило глобально неактивно">
                            Неактивно глобально
                          </span>
                        )}
                      </div>
                      {rule.description && (
                        <small className="rule-description">{rule.description}</small>
                      )}
                    </div>
                    <span>{rule.analyzerType}</span>
                    <SeverityBadge value={rule.effectiveSeverity} />
                    <button
                      type="button"
                      className="gh-button compact"
                      disabled={isBusy}
                      onClick={() => void handleToggleRule(project, rule, true)}
                    >
                      {isBusy && <Loader2 size={12} className="spin" />}
                      Включить
                    </button>
                  </div>
                );
              })}
            </section>
          ))}
        </div>
      )}

      {configuring && (
        <div className="modal-backdrop" onMouseDown={() => setConfiguring(false)}>
          <div className="modal modal-wide" onMouseDown={(e) => e.stopPropagation()}>
            <div className="modal-head">
              <div>
                <span className="eyebrow">НАСТРОЙКА ПРАВИЛ</span>
                <h2>Правила проекта</h2>
              </div>
              <button
                type="button"
                className="header-icon"
                onClick={() => setConfiguring(false)}
                aria-label="Закрыть"
              >
                <X size={18} />
              </button>
            </div>
            <label>
              Выберите проект
              <select
                className="select-field"
                style={{ width: "100%", marginTop: 6 }}
                value={targetProjectId ?? ""}
                onChange={(e) => setTargetProjectId(Number(e.target.value))}
              >
                {projects.map((p) => (
                  <option key={p.id} value={p.id}>
                    {p.name}
                  </option>
                ))}
              </select>
            </label>
            <div className="modal-list">
              {targetRules.map((r) => {
                const isBusy = targetProject ? togglingKey === `${targetProject.id}:${r.id}` : false;
                const hasOverride = r.severityOverride !== null && r.severityOverride !== r.defaultSeverity;
                const hasCustomConfig = r.configuration !== null && Object.keys(r.configuration).length > 0;
                return (
                  <div className="modal-list-row" key={r.id}>
                    <div className="modal-rule-info">
                      <div className="rule-name-row">
                        <b className="rule-modal-title">
                          <code className="rule-code">{r.code}</code> · {r.name}
                        </b>
                        {!r.isActive && (
                          <span className="inactive-rule-badge">Неактивно глобально</span>
                        )}
                        {hasCustomConfig && (
                          <span className="custom-rule-badge">Настроено</span>
                        )}
                      </div>
                      <small>
                        {r.analyzerType} · {r.effectiveSeverity}
                        {hasOverride ? ` (по умолчанию: ${r.defaultSeverity})` : ""}
                      </small>
                      {r.description && <small className="rule-description">{r.description}</small>}
                    </div>
                    <div className="rule-actions-cell">
                      <button
                        type="button"
                        className="gh-button compact"
                        disabled={!targetProject}
                        onClick={() =>
                          targetProject && setEditingRule({ project: targetProject, rule: r })
                        }
                      >
                        <Settings size={12} /> Настроить
                      </button>
                      <button
                        type="button"
                        className={`switch ${r.isEnabled ? "on" : ""}`}
                        disabled={isBusy || !targetProject}
                        onClick={() =>
                          targetProject && void handleToggleRule(targetProject, r, !r.isEnabled)
                        }
                        aria-label={`Переключить ${r.code}`}
                        aria-pressed={r.isEnabled}
                      >
                        <i />
                      </button>
                    </div>
                  </div>
                );
              })}
              {targetRules.length === 0 && (
                <div className="empty-state">Список правил для выбранного проекта пуст.</div>
              )}
            </div>
            <div className="modal-actions">
              <button
                type="button"
                className="gh-button primary"
                onClick={() => setConfiguring(false)}
              >
                Готово
              </button>
            </div>
          </div>
        </div>
      )}

      {editingRule && (
        <RuleConfigModal
          project={editingRule.project}
          rule={editingRule.rule}
          onClose={() => setEditingRule(null)}
          onSaved={(updated) => {
            setRulesByProject((prev) => ({
              ...prev,
              [editingRule.project.id]: (prev[editingRule.project.id] ?? []).map((item) =>
                item.id === updated.id ? updated : item
              )
            }));
            setEditingRule(null);
            onToast(`Настройки правила ${updated.code} сохранены.`);
          }}
        />
      )}
    </>
  );
}
