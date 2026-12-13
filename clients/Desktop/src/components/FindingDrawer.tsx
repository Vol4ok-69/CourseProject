import { Copy, ExternalLink, Loader2, X } from "lucide-react";
import { useState } from "react";
import { getCommit } from "../api/commitsApi";
import { formatApiError } from "../api/errors";
import { getProject } from "../api/projectsApi";
import { openExternalUrl } from "../api/runtime";
import type { AnalysisResultDto } from "../types/api";
import { shortCommitHash } from "../utils/format";
import { buildGitHubFileUrl } from "../utils/selectorPath";
import { SeverityBadge } from "./SeverityBadge";

interface FindingDrawerProps {
  finding: AnalysisResultDto;
  projectId?: number;
  projectName?: string;
  repoUrl?: string;
  commitId?: number;
  commitHash?: string;
  onClose: () => void;
  onToast: (message: string) => void;
}

export function FindingDrawer({
  finding,
  projectId,
  projectName,
  repoUrl,
  commitId,
  commitHash,
  onClose,
  onToast
}: FindingDrawerProps) {
  const [openingGitHub, setOpeningGitHub] = useState(false);

  const hasColumn = Boolean(finding.columnNumber && finding.columnNumber > 0);
  const displayLocation =
    finding.lineNumber > 0
      ? hasColumn
        ? `${finding.filePath}:${finding.lineNumber}:${finding.columnNumber}`
        : `${finding.filePath}:${finding.lineNumber}`
      : finding.filePath;

  const handleCopyPath = async () => {
    try {
      if (navigator.clipboard?.writeText) {
        await navigator.clipboard.writeText(displayLocation);
        onToast("Путь скопирован.");
      } else {
        onToast("Буфер обмена недоступен в текущей среде.");
      }
    } catch {
      onToast("Не удалось скопировать путь.");
    }
  };

  const handleOpenGitHub = async () => {
    setOpeningGitHub(true);
    try {
      let resolvedRepoUrl = repoUrl?.trim() ?? "";
      let resolvedCommitHash = commitHash?.trim() ?? "";

      if (!resolvedRepoUrl && projectId && projectId > 0) {
        const project = await getProject(String(projectId));
        resolvedRepoUrl = project.repoUrl;
      }

      if (!resolvedCommitHash && projectId && projectId > 0 && commitId && commitId > 0) {
        const commit = await getCommit(String(projectId), String(commitId));
        resolvedCommitHash = commit.commitHash;
      }

      const url = buildGitHubFileUrl(
        resolvedRepoUrl,
        resolvedCommitHash,
        finding.filePath,
        finding.lineNumber
      );

      if (!url) {
        onToast("Недостаточно данных для формирования ссылки на файл в GitHub.");
        return;
      }

      await openExternalUrl(url);
    } catch (err) {
      onToast(formatApiError(err));
    } finally {
      setOpeningGitHub(false);
    }
  };

  const canAttemptGitHub = Boolean((repoUrl || projectId) && (commitHash || (projectId && commitId)));

  return (
    <div className="drawer-backdrop" onMouseDown={onClose}>
      <aside className="finding-drawer" onMouseDown={(e) => e.stopPropagation()}>
        <div className="drawer-head">
          <span className="eyebrow">РЕЗУЛЬТАТ АНАЛИЗА · #{finding.id}</span>
          <button type="button" className="header-icon" onClick={onClose} aria-label="Закрыть">
            <X size={18} />
          </button>
        </div>

        <div className="drawer-title">
          <div className="rule-name-row">
            <SeverityBadge value={finding.severity} />
            {finding.diagnosticCode && (
              <code className="diagnostic-code-badge">{finding.diagnosticCode}</code>
            )}
          </div>
          <h2>{finding.rule}</h2>
          <p>{finding.message}</p>
        </div>

        <div className="detail-block">
          <label>ПРАВИЛО</label>
          <div className="rule-name-row">
            <b>{finding.rule}</b>
            {finding.diagnosticCode && (
              <code className="diagnostic-code-badge">{finding.diagnosticCode}</code>
            )}
          </div>
          <small>{finding.analyzerType} Analyzer</small>
        </div>

        <div className="detail-block">
          <label>РАСПОЛОЖЕНИЕ</label>
          <b className="mono">{finding.filePath}</b>
          <small>
            Строка {finding.lineNumber}
            {hasColumn ? `, столбец ${finding.columnNumber}` : ""}
            {projectName ? ` · Проект ${projectName}` : ""}
            {commitHash ? ` · Коммит ${shortCommitHash(commitHash)}` : ""}
          </small>
        </div>

        <div className="detail-block">
          <label>РЕКОМЕНДАЦИЯ</label>
          <p>
            {finding.recommendation ||
              "Проверьте участок кода и устраните причину обнаружения в соответствии с рекомендациями правила."}
          </p>
        </div>

        <div className="drawer-actions">
          <button type="button" className="gh-button" onClick={() => void handleCopyPath()}>
            <Copy size={14} /> Копировать путь
          </button>
          <button
            type="button"
            className="gh-button primary"
            disabled={openingGitHub || !canAttemptGitHub}
            onClick={() => void handleOpenGitHub()}
          >
            {openingGitHub ? <Loader2 size={14} className="spin" /> : <ExternalLink size={14} />}
            Открыть на GitHub
          </button>
        </div>
      </aside>
    </div>
  );
}
