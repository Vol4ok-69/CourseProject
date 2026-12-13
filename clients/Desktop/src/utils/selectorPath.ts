const POSITIVE_INT32_REGEX = /^[1-9]\d*$/;
const MAX_INT32 = 2147483647;

/**
 * Кодирует селектор проекта/коммита для безопасной передачи в одном сегменте пути REST API.
 * Положительные целые ID (Int32) передаются без изменений; остальные значения кодируются как `sel_<base64url>` от UTF-8.
 */
export function encodeSelector(selector: string): string {
  const value = selector.trim();
  if (!value) {
    throw new Error("Селектор не может быть пустым.");
  }

  if (POSITIVE_INT32_REGEX.test(value)) {
    const numeric = Number(value);
    if (numeric <= MAX_INT32) {
      return value;
    }
  }

  const bytes = new TextEncoder().encode(value);
  let binary = "";
  for (let i = 0; i < bytes.length; i += 1) {
    binary += String.fromCharCode(bytes[i]);
  }

  const base64Url = btoa(binary).replace(/=+$/g, "").replace(/\+/g, "-").replace(/\//g, "_");
  return `sel_${base64Url}`;
}

/**
 * Формирует ссылку на файл и строку конкретного коммита в GitHub.
 */
export function buildGitHubFileUrl(
  repoUrl: string,
  commitHash: string,
  filePath: string,
  lineNumber?: number
): string | null {
  const trimmedRepo = repoUrl.trim().replace(/\.git$/i, "").replace(/\/+$/g, "");
  const trimmedCommit = commitHash.trim();
  const normalizedPath = filePath.trim().replace(/\\/g, "/").replace(/^\/+/g, "");

  if (!trimmedRepo || !trimmedCommit || !normalizedPath) {
    return null;
  }

  const encodedPath = normalizedPath
    .split("/")
    .map((segment) => encodeURIComponent(segment))
    .join("/");

  const base = `${trimmedRepo}/blob/${encodeURIComponent(trimmedCommit)}/${encodedPath}`;
  return lineNumber && lineNumber > 0 ? `${base}#L${lineNumber}` : base;
}
