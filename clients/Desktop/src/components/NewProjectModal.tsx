import { X } from "lucide-react";

interface NewProjectModalProps {
  name: string;
  url: string;
  onNameChange: (value: string) => void;
  onUrlChange: (value: string) => void;
  onClose: () => void;
  onCreate: () => void;
}

export function NewProjectModal({
  name,
  url,
  onNameChange,
  onUrlChange,
  onClose,
  onCreate
}: NewProjectModalProps) {
  return (
    <div className="modal-backdrop" onMouseDown={onClose}>
      <div className="modal" onMouseDown={(e) => e.stopPropagation()}>
        <div className="modal-head">
          <div>
            <span className="eyebrow">ПРОЕКТ</span>
            <h2>Создать проект</h2>
          </div>
          <button className="header-icon" onClick={onClose}><X size={18} /></button>
        </div>
        <label>
          Название проекта
          <input
            className="field"
            value={name}
            onChange={(e) => onNameChange(e.target.value)}
            placeholder="Например, CourseProject"
          />
        </label>
        <div style={{ height: 10 }} />
        <label>
          GitHub repository URL
          <input
            className="field"
            value={url}
            onChange={(e) => onUrlChange(e.target.value)}
            placeholder="https://github.com/owner/repository"
          />
        </label>
        <p className="helper">Демо-режим: проект будет добавлен в локальный список без обращения к серверу.</p>
        <div className="modal-actions">
          <button className="gh-button" onClick={onClose}>Отмена</button>
          <button className="gh-button primary" onClick={onCreate}>Создать проект</button>
        </div>
      </div>
    </div>
  );
}
