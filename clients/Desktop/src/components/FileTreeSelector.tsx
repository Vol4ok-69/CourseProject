import { ChevronDown, ChevronRight, FileCode2, Folder, FolderOpen } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import {
  collectAllFolderIds,
  getNodeCheckState,
  type FileTreeCheckState,
  type FileTreeNode
} from "../utils/fileTree";

interface FileTreeSelectorProps {
  nodes: FileTreeNode[];
  selectedFiles: ReadonlySet<string>;
  searchQuery: string;
  onToggleFiles: (filePaths: string[], checked: boolean) => void;
}

interface TriStateCheckboxProps {
  state: FileTreeCheckState;
  ariaLabel: string;
  onChange: () => void;
}

function TriStateCheckbox({ state, ariaLabel, onChange }: TriStateCheckboxProps) {
  const inputRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    if (inputRef.current) {
      inputRef.current.indeterminate = state === "indeterminate";
    }
  }, [state]);

  return (
    <input
      ref={inputRef}
      type="checkbox"
      checked={state === "checked"}
      onChange={onChange}
      aria-label={ariaLabel}
    />
  );
}

export function FileTreeSelector({
  nodes,
  selectedFiles,
  searchQuery,
  onToggleFiles
}: FileTreeSelectorProps) {
  const [expandedIds, setExpandedIds] = useState<Set<string>>(() => new Set());
  const isSearching = searchQuery.trim().length > 0;

  const toggleExpand = (folderId: string) => {
    setExpandedIds((prev) => {
      const next = new Set(prev);
      if (next.has(folderId)) {
        next.delete(folderId);
      } else {
        next.add(folderId);
      }
      return next;
    });
  };

  const renderNode = (node: FileTreeNode) => {
    const state = getNodeCheckState(node, selectedFiles);

    if (node.type === "folder") {
      const isExpanded = isSearching || expandedIds.has(node.id);
      const selectedFileCount =
        state === "indeterminate"
          ? node.filePaths.filter((p) => selectedFiles.has(p)).length
          : 0;

      return (
        <div key={node.id} className="ft-node">
          <div className="ft-row">
            <button
              type="button"
              className="ft-chevron"
              onClick={() => toggleExpand(node.id)}
              aria-label={isExpanded ? `Свернуть папку ${node.name}` : `Развернуть папку ${node.name}`}
              aria-expanded={isExpanded}
            >
              {isExpanded ? <ChevronDown size={13} /> : <ChevronRight size={13} />}
            </button>

            <TriStateCheckbox
              state={state}
              ariaLabel={`Папка ${node.name}`}
              onChange={() => onToggleFiles(node.filePaths, state !== "checked")}
            />

            <button
              type="button"
              className="ft-node-btn"
              onClick={() => toggleExpand(node.id)}
              title={node.id}
            >
              <span className="ft-icon" aria-hidden="true">
                {isExpanded ? <FolderOpen size={14} /> : <Folder size={14} />}
              </span>
              <span className="ft-name">{node.name}</span>
            </button>

            <span className="ft-count">
              {state === "indeterminate"
                ? `${selectedFileCount}/${node.filePaths.length} · ${node.findingsCount}`
                : node.findingsCount}
            </span>
          </div>

          {isExpanded && node.children.length > 0 && (
            <div className="ft-children">{node.children.map(renderNode)}</div>
          )}
        </div>
      );
    }

    return (
      <div key={node.id} className="ft-node">
        <label className="ft-row ft-file-row" title={node.fullPath ?? node.name}>
          <span className="ft-chevron-spacer" aria-hidden="true" />
          <TriStateCheckbox
            state={state}
            ariaLabel={`Файл ${node.fullPath ?? node.name}`}
            onChange={() => onToggleFiles(node.filePaths, state !== "checked")}
          />
          <span className="ft-icon" aria-hidden="true">
            <FileCode2 size={14} />
          </span>
          <span className="mono ft-name">{node.name}</span>
          <span className="ft-count">{node.findingsCount}</span>
        </label>
      </div>
    );
  };

  return (
    <div className="ft-tree" role="group" aria-label="Файлы для промпта">
      <div className="ft-toolbar">
        <button
          type="button"
          className="pb-text-link"
          disabled={isSearching || nodes.length === 0}
          onClick={() => setExpandedIds(new Set(collectAllFolderIds(nodes)))}
        >
          Развернуть
        </button>
        <span className="pb-dot-sep" aria-hidden="true">
          ·
        </span>
        <button
          type="button"
          className="pb-text-link"
          disabled={isSearching || nodes.length === 0}
          onClick={() => setExpandedIds(new Set())}
        >
          Свернуть
        </button>
      </div>

      <div className="ft-body">
        {nodes.map(renderNode)}
        {nodes.length === 0 && (
          <div className="empty-state" style={{ padding: 12 }}>
            Файлы не найдены.
          </div>
        )}
      </div>
    </div>
  );
}
