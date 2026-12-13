const GITHUB_REPO_URL_REGEX = /^https:\/\/github\.com\/[^/\s]+\/[^/\s]+?(?:\.git)?\/?$/i;

export function extractRepoSlug(repoUrl: string): string {
  const cleaned = repoUrl.trim().replace(/\.git$/i, "").replace(/\/+$/g, "");
  const match = cleaned.match(/^https?:\/\/github\.com\/(.+)$/i);
  return match ? match[1] : cleaned;
}

export function isValidGitHubRepoUrl(repoUrl: string): boolean {
  return GITHUB_REPO_URL_REGEX.test(repoUrl.trim());
}

export function shortCommitHash(commitHash: string): string {
  const value = commitHash.trim();
  return value.length > 7 ? value.slice(0, 7) : value;
}

export function formatDateTime(iso: string | null | undefined): string {
  if (!iso) {
    return "—";
  }

  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) {
    return iso;
  }

  return new Intl.DateTimeFormat("ru-RU", {
    day: "2-digit",
    month: "2-digit",
    year: "numeric",
    hour: "2-digit",
    minute: "2-digit"
  }).format(date);
}
