import { AlertCircle, Loader2, RotateCcw, X } from "lucide-react";
import { useState, type FormEvent } from "react";
import { formatApiError } from "../api/errors";
import { updateProjectRule } from "../api/rulesApi";
import type { ProjectRuleDto, Severity, UpdateProjectRuleDto } from "../types/api";

interface RuleConfigModalProps {
  project: { id: number; name: string };
  rule: ProjectRuleDto;
  onClose: () => void;
  onSaved: (updated: ProjectRuleDto) => void;
}

const SEVERITY_OPTIONS: Severity[] = ["Info", "Warning", "Error", "Critical"];

const PARAMETER_LABELS: Record<string, string> = {
  maxLines: "Максимум строк (maxLines)",
  ignoreBlankAndComments: "Игнорировать пустые строки и комментарии",
  ignoreGeneratedFiles: "Пропускать автогенерируемые файлы (*.g.cs, *.Designer.cs)",
  additionalPlaceholders: "Дополнительные плейсхолдеры (по одному на строку)",
  excludedPaths: "Исключённые пути / glob-шаблоны (по одному на строку)"
};

type ParamDraftValue = string | boolean;

function isPlainObject(value: unknown): value is Record<string, unknown> {
  return value !== null && typeof value === "object" && !Array.isArray(value);
}

function buildInitialDraft(rule: ProjectRuleDto): Record<string, ParamDraftValue> {
  const defaults = rule.defaultConfiguration;
  if (!isPlainObject(defaults)) {
    return {};
  }

  const source = isPlainObject(rule.effectiveConfiguration)
    ? rule.effectiveConfiguration
    : defaults;

  const draft: Record<string, ParamDraftValue> = {};
  for (const [key, defaultValue] of Object.entries(defaults)) {
    const currentValue = key in source ? source[key] : defaultValue;
    if (typeof defaultValue === "boolean") {
      draft[key] = typeof currentValue === "boolean" ? currentValue : defaultValue;
    } else if (typeof defaultValue === "number") {
      draft[key] = typeof currentValue === "number" ? String(currentValue) : String(defaultValue);
    } else if (Array.isArray(defaultValue)) {
      const arr = Array.isArray(currentValue) ? currentValue : defaultValue;
      draft[key] = arr.map((item) => String(item)).join("\n");
    }
  }
  return draft;
}

export function RuleConfigModal({ project, rule, onClose, onSaved }: RuleConfigModalProps) {
  const [severityChoice, setSeverityChoice] = useState<string>(rule.severityOverride ?? "default");
  const [paramDraft, setParamDraft] = useState<Record<string, ParamDraftValue>>(() =>
    buildInitialDraft(rule)
  );
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const defaultConfig = isPlainObject(rule.defaultConfiguration) ? rule.defaultConfiguration : null;
  const paramEntries = defaultConfig ? Object.entries(defaultConfig) : [];

  const handleSave = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);

    const payload: UpdateProjectRuleDto = {
      isEnabled: rule.isEnabled
    };

    if (severityChoice === "default") {
      payload.resetSeverityOverride = true;
    } else {
      payload.severityOverride = severityChoice as Severity;
    }

    if (defaultConfig && paramEntries.length > 0) {
      const config: Record<string, unknown> = {};
      for (const [key, defaultValue] of paramEntries) {
        const draftValue = paramDraft[key];
        if (typeof defaultValue === "boolean") {
          config[key] = Boolean(draftValue);
        } else if (typeof defaultValue === "number") {
          const parsed = Number(String(draftValue ?? "").trim());
          if (!Number.isFinite(parsed) || !Number.isInteger(parsed)) {
            setError(`Параметр '${key}' должен быть целым числом.`);
            return;
          }
          config[key] = parsed;
        } else if (Array.isArray(defaultValue)) {
          config[key] = String(draftValue ?? "")
            .split(/\r?\n/)
            .map((line) => line.trim())
            .filter((line) => line.length > 0);
        }
      }
      payload.configuration = config;
    }

    setSubmitting(true);
    try {
      const updated = await updateProjectRule(String(project.id), rule.id, payload);
      onSaved(updated);
    } catch (err) {
      setError(formatApiError(err));
    } finally {
      setSubmitting(false);
    }
  };

  const handleReset = async () => {
    setError(null);
    setSubmitting(true);
    try {
      const updated = await updateProjectRule(String(project.id), rule.id, {
        isEnabled: rule.isEnabled,
        resetSeverityOverride: true,
        resetConfiguration: true
      });
      onSaved(updated);
    } catch (err) {
      setError(formatApiError(err));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="modal-backdrop" onMouseDown={() => !submitting && onClose()}>
      <div className="modal modal-wide" onMouseDown={(e) => e.stopPropagation()}>
        <div className="modal-head">
          <div>
            <span className="eyebrow">
              НАСТРОЙКА ПРАВИЛА · {project.name}
            </span>
            <h2>
              <code className="rule-code">{rule.code}</code> · {rule.name}
            </h2>
          </div>
          <button
            type="button"
            className="header-icon"
            disabled={submitting}
            onClick={onClose}
            aria-label="Закрыть"
          >
            <X size={18} />
          </button>
        </div>

        <form onSubmit={(e) => void handleSave(e)} className="modal-form">
          {error && (
            <div className="alert-error" role="alert">
              <AlertCircle size={16} />
              <span>{error}</span>
            </div>
          )}

          {rule.description && (
            <p className="helper" style={{ fontSize: 11.5 }}>
              {rule.description}
            </p>
          )}

          <label>
            Уровень критичности
            <select
              className="select-field"
              style={{ width: "100%", marginTop: 6 }}
              value={severityChoice}
              onChange={(e) => setSeverityChoice(e.target.value)}
              disabled={submitting}
            >
              <option value="default">По умолчанию ({rule.defaultSeverity})</option>
              {SEVERITY_OPTIONS.map((sev) => (
                <option key={sev} value={sev}>
                  {sev}
                </option>
              ))}
            </select>
          </label>

          <div className="rule-config-section">
            <div className="rule-config-section-title">Параметры правила</div>
            {paramEntries.length === 0 ? (
              <p className="helper" style={{ margin: 0 }}>
                У этого правила нет настраиваемых параметров — можно изменить только уровень
                критичности.
              </p>
            ) : (
              <div className="rule-config-fields">
                {paramEntries.map(([key, defaultValue]) => {
                  const label = PARAMETER_LABELS[key] ?? key;

                  if (typeof defaultValue === "boolean") {
                    const checked = Boolean(paramDraft[key]);
                    return (
                      <label className="rule-config-checkbox" key={key}>
                        <input
                          type="checkbox"
                          checked={checked}
                          onChange={(e) =>
                            setParamDraft((prev) => ({ ...prev, [key]: e.target.checked }))
                          }
                          disabled={submitting}
                        />
                        <span>{label}</span>
                      </label>
                    );
                  }

                  if (typeof defaultValue === "number") {
                    return (
                      <label key={key}>
                        {label}
                        <input
                          className="field mono"
                          type="number"
                          value={String(paramDraft[key] ?? "")}
                          onChange={(e) =>
                            setParamDraft((prev) => ({ ...prev, [key]: e.target.value }))
                          }
                          disabled={submitting}
                        />
                      </label>
                    );
                  }

                  if (Array.isArray(defaultValue)) {
                    return (
                      <label key={key}>
                        {label}
                        <textarea
                          className="field mono rule-config-textarea"
                          rows={3}
                          value={String(paramDraft[key] ?? "")}
                          onChange={(e) =>
                            setParamDraft((prev) => ({ ...prev, [key]: e.target.value }))
                          }
                          disabled={submitting}
                        />
                      </label>
                    );
                  }

                  return null;
                })}
              </div>
            )}
          </div>

          <div className="modal-actions modal-actions-split">
            <button
              type="button"
              className="gh-button"
              disabled={submitting}
              onClick={() => void handleReset()}
            >
              <RotateCcw size={13} /> Сбросить по умолчанию
            </button>
            <div className="inline-actions">
              <button type="button" className="gh-button" disabled={submitting} onClick={onClose}>
                Отмена
              </button>
              <button type="submit" className="gh-button primary" disabled={submitting}>
                {submitting && <Loader2 size={13} className="spin" />}
                Сохранить
              </button>
            </div>
          </div>
        </form>
      </div>
    </div>
  );
}
