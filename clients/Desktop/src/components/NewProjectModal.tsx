import { AlertCircle, Loader2, X } from "lucide-react";
import { useState, type FormEvent } from "react";
import { formatApiError } from "../api/errors";
import { createProject } from "../api/projectsApi";
import type { ProjectDto } from "../types/api";
import { isValidGitHubRepoUrl } from "../utils/format";

interface NewProjectModalProps {
  onClose: () => void;
  onCreated: (project: ProjectDto) => void;
}

export function NewProjectModal({ onClose, onCreated }: NewProjectModalProps) {
  const [name, setName] = useState("");
  const [repoUrl, setRepoUrl] = useState("");
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);

    const trimmedName = name.trim();
    const trimmedUrl = repoUrl.trim();

    if (trimmedName.length < 3 || trimmedName.length > 50) {
      setError("Название проекта должно содержать от 3 до 50 символов.");
      return;
    }

    if (!isValidGitHubRepoUrl(trimmedUrl)) {
      setError("Укажите корректный URL репозитория в формате https://github.com/owner/repository.");
      return;
    }

    setSubmitting(true);
    try {
      const created = await createProject({
        name: trimmedName,
        repoUrl: trimmedUrl
      });
      onCreated(created);
    } catch (err) {
      setError(formatApiError(err));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="modal-backdrop" onMouseDown={() => !submitting && onClose()}>
      <div className="modal" onMouseDown={(e) => e.stopPropagation()}>
        <div className="modal-head">
          <div>
            <span className="eyebrow">ПРОЕКТ</span>
            <h2>Создать проект</h2>
          </div>
          <button
            type="button"
            className="header-icon"
            onClick={onClose}
            disabled={submitting}
            aria-label="Закрыть"
          >
            <X size={18} />
          </button>
        </div>

        <form onSubmit={(e) => void handleSubmit(e)} className="modal-form">
          {error && (
            <div className="alert-error" role="alert">
              <AlertCircle size={16} />
              <span>{error}</span>
            </div>
          )}

          <label>
            Название проекта (3–50 символов)
            <input
              className="field"
              value={name}
              onChange={(e) => setName(e.target.value)}
              placeholder="Например, CourseProject"
              disabled={submitting}
              autoFocus
            />
          </label>

          <label>
            GitHub repository URL
            <input
              className="field mono"
              value={repoUrl}
              onChange={(e) => setRepoUrl(e.target.value)}
              placeholder="https://github.com/owner/repository"
              disabled={submitting}
            />
          </label>

          <p className="helper">
            Поддерживаются ссылки вида <code>https://github.com/owner/repo</code> (с необязательным <code>.git</code> или <code>/</code> в конце).
          </p>

          <div className="modal-actions">
            <button type="button" className="gh-button" onClick={onClose} disabled={submitting}>
              Отмена
            </button>
            <button type="submit" className="gh-button primary" disabled={submitting}>
              {submitting && <Loader2 size={13} className="spin" />}
              Создать проект
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}
