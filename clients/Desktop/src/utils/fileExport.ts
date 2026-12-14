interface SaveFilePickerAcceptType {
  description?: string;
  accept: Record<string, string[]>;
}

interface SaveFilePickerOptions {
  suggestedName?: string;
  types?: SaveFilePickerAcceptType[];
}

interface FileSystemWritableFileStreamLike {
  write(data: string): Promise<void>;
  close(): Promise<void>;
}

interface FileSystemFileHandleLike {
  createWritable(): Promise<FileSystemWritableFileStreamLike>;
}

type ShowSaveFilePickerFn = (options?: SaveFilePickerOptions) => Promise<FileSystemFileHandleLike>;

export async function copyTextToClipboard(text: string): Promise<boolean> {
  if (typeof navigator !== "undefined" && navigator.clipboard?.writeText) {
    try {
      await navigator.clipboard.writeText(text);
      return true;
    } catch {
      // Fallback на execCommand ниже
    }
  }

  if (typeof document === "undefined") {
    return false;
  }

  const textarea = document.createElement("textarea");
  textarea.value = text;
  textarea.setAttribute("readonly", "");
  textarea.style.position = "fixed";
  textarea.style.top = "-9999px";
  textarea.style.left = "-9999px";
  document.body.appendChild(textarea);

  try {
    textarea.focus();
    textarea.select();
    return document.execCommand("copy");
  } catch {
    return false;
  } finally {
    document.body.removeChild(textarea);
  }
}

export async function saveTextFile(
  filename: string,
  content: string,
  mimeType = "application/json;charset=utf-8"
): Promise<"saved" | "cancelled"> {
  const picker =
    typeof window !== "undefined"
      ? ((window as unknown as { showSaveFilePicker?: ShowSaveFilePickerFn }).showSaveFilePicker ??
        undefined)
      : undefined;

  if (picker) {
    const isMarkdown = filename.toLowerCase().endsWith(".md");
    try {
      const handle = await picker({
        suggestedName: filename,
        types: [
          isMarkdown
            ? { description: "Markdown", accept: { "text/markdown": [".md"] } }
            : { description: "JSON", accept: { "application/json": [".json"] } }
        ]
      });
      const writable = await handle.createWritable();
      await writable.write(content);
      await writable.close();
      return "saved";
    } catch (err) {
      if (err instanceof DOMException && err.name === "AbortError") {
        return "cancelled";
      }
      if (err instanceof Error && err.name === "AbortError") {
        return "cancelled";
      }
      // Fallback на скачивание через Blob при ошибке API
    }
  }

  const blob = new Blob([content], { type: mimeType });
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = filename;
  link.style.display = "none";
  document.body.appendChild(link);
  try {
    link.click();
    return "saved";
  } finally {
    document.body.removeChild(link);
    URL.revokeObjectURL(url);
  }
}

function sanitizeSegment(raw: string | undefined, fallback: string): string {
  const cleaned = (raw ?? "")
    .trim()
    .toLowerCase()
    .replace(/[^a-z0-9._-]+/g, "-")
    .replace(/^-+|-+$/g, "");
  return cleaned.length > 0 ? cleaned.slice(0, 48) : fallback;
}

export function buildExportFilename(
  projectName: string | undefined,
  commitHash: string | undefined,
  analysisId: number,
  extension: "json" | "md"
): string {
  const projectSlug = sanitizeSegment(projectName, "project");
  const rawHash = (commitHash ?? "").trim().slice(0, 7);
  const hashSlug = sanitizeSegment(rawHash, "head");
  return `netscope-${projectSlug}-${hashSlug}-analysis-${analysisId}.${extension}`;
}
