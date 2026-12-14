export type FileTreeCheckState = "checked" | "unchecked" | "indeterminate";

export interface FileTreeNode {
  id: string;
  name: string;
  type: "folder" | "file";
  fullPath?: string;
  findingsCount: number;
  filePaths: string[];
  children: FileTreeNode[];
}

interface MutableFolderNode {
  id: string;
  name: string;
  folders: Map<string, MutableFolderNode>;
  files: Map<string, FileTreeNode>;
}

function normalizeSlashes(path: string): string {
  return path.replace(/\\/g, "/");
}

function finalizeFolder(folder: MutableFolderNode): FileTreeNode {
  const childFolders = Array.from(folder.folders.values())
    .map(finalizeFolder)
    .sort((a, b) => a.name.localeCompare(b.name));

  const childFiles = Array.from(folder.files.values()).sort((a, b) =>
    a.name.localeCompare(b.name)
  );

  const children = [...childFolders, ...childFiles];
  let findingsCount = 0;
  const filePaths: string[] = [];

  for (const child of children) {
    findingsCount += child.findingsCount;
    filePaths.push(...child.filePaths);
  }

  return {
    id: folder.id,
    name: folder.name,
    type: "folder",
    findingsCount,
    filePaths,
    children
  };
}

export function buildFileTree(
  fileStats: Array<{ filePath: string; count: number }>
): FileTreeNode[] {
  const root: MutableFolderNode = {
    id: "",
    name: "",
    folders: new Map(),
    files: new Map()
  };

  for (const stat of fileStats) {
    const rawPath = stat.filePath ?? "";
    const normalized = normalizeSlashes(rawPath).replace(/^\/+|\/+$/g, "");
    const segments = normalized.split("/").filter((s) => s.length > 0);

    if (segments.length === 0) {
      const key = "__empty__";
      const existing = root.files.get(key);
      if (existing) {
        existing.findingsCount += stat.count;
        if (!existing.filePaths.includes(rawPath)) {
          existing.filePaths.push(rawPath);
        }
      } else {
        root.files.set(key, {
          id: "(без файла)",
          name: "(без файла)",
          type: "file",
          fullPath: rawPath,
          findingsCount: stat.count,
          filePaths: [rawPath],
          children: []
        });
      }
      continue;
    }

    let current = root;
    for (let i = 0; i < segments.length - 1; i++) {
      const segment = segments[i]!;
      const folderId = current.id ? `${current.id}/${segment}` : segment;
      let nextFolder = current.folders.get(segment);
      if (!nextFolder) {
        nextFolder = {
          id: folderId,
          name: segment,
          folders: new Map(),
          files: new Map()
        };
        current.folders.set(segment, nextFolder);
      }
      current = nextFolder;
    }

    const fileName = segments[segments.length - 1]!;
    const fileId = current.id ? `${current.id}/${fileName}` : fileName;
    const existingFile = current.files.get(fileName);
    if (existingFile) {
      existingFile.findingsCount += stat.count;
      if (!existingFile.filePaths.includes(rawPath)) {
        existingFile.filePaths.push(rawPath);
      }
    } else {
      current.files.set(fileName, {
        id: fileId,
        name: fileName,
        type: "file",
        fullPath: rawPath,
        findingsCount: stat.count,
        filePaths: [rawPath],
        children: []
      });
    }
  }

  return finalizeFolder(root).children;
}

export function filterFileTree(nodes: FileTreeNode[], query: string): FileTreeNode[] {
  const q = normalizeSlashes(query).trim().toLowerCase();
  if (!q) {
    return nodes;
  }

  const result: FileTreeNode[] = [];

  for (const node of nodes) {
    const matchesSelf =
      node.name.toLowerCase().includes(q) || node.id.toLowerCase().includes(q);

    if (matchesSelf) {
      result.push(node);
      continue;
    }

    if (node.type === "folder") {
      const filteredChildren = filterFileTree(node.children, q);
      if (filteredChildren.length > 0) {
        let findingsCount = 0;
        const filePaths: string[] = [];
        for (const child of filteredChildren) {
          findingsCount += child.findingsCount;
          filePaths.push(...child.filePaths);
        }
        result.push({
          ...node,
          findingsCount,
          filePaths,
          children: filteredChildren
        });
      }
    }
  }

  return result;
}

export function getNodeCheckState(
  node: FileTreeNode,
  selectedFiles: ReadonlySet<string>
): FileTreeCheckState {
  if (node.filePaths.length === 0) {
    return "unchecked";
  }

  let selectedCount = 0;
  for (const path of node.filePaths) {
    if (selectedFiles.has(path)) {
      selectedCount += 1;
    }
  }

  if (selectedCount === 0) {
    return "unchecked";
  }
  if (selectedCount === node.filePaths.length) {
    return "checked";
  }
  return "indeterminate";
}

export function collectAllFolderIds(nodes: FileTreeNode[]): string[] {
  const ids: string[] = [];
  for (const node of nodes) {
    if (node.type === "folder") {
      ids.push(node.id);
      ids.push(...collectAllFolderIds(node.children));
    }
  }
  return ids;
}
