export const DEFAULT_API_BASE_URL = "http://localhost:5000";

export const AUTH_STORAGE_KEYS = {
  apiBaseUrl: "netscope.apiBaseUrl",
  accessToken: "netscope.accessToken"
} as const;

export function normalizeApiBaseUrl(raw: string): string | null {
  const trimmed = raw.trim();
  if (!trimmed) {
    return null;
  }

  if (!trimmed.startsWith("http://") && !trimmed.startsWith("https://")) {
    return null;
  }

  try {
    const parsed = new URL(trimmed);
    if (parsed.protocol !== "http:" && parsed.protocol !== "https:") {
      return null;
    }

    const cleanPath = parsed.pathname.replace(/\/+$/g, "");
    return `${parsed.origin}${cleanPath}`;
  } catch {
    return null;
  }
}

export function loadApiBaseUrl(): string {
  try {
    const saved = localStorage.getItem(AUTH_STORAGE_KEYS.apiBaseUrl);
    if (saved) {
      const normalized = normalizeApiBaseUrl(saved);
      if (normalized) {
        return normalized;
      }
    }
  } catch {
    // ignore storage errors
  }
  return DEFAULT_API_BASE_URL;
}

export function saveApiBaseUrl(url: string): string {
  const normalized = normalizeApiBaseUrl(url);
  if (!normalized) {
    throw new Error("Некорректный URL сервера. Укажите адрес вида http://localhost:5000");
  }
  try {
    localStorage.setItem(AUTH_STORAGE_KEYS.apiBaseUrl, normalized);
  } catch {
    // ignore storage errors
  }
  return normalized;
}

export function loadAccessToken(): string | null {
  try {
    const token = localStorage.getItem(AUTH_STORAGE_KEYS.accessToken);
    return token && token.trim().length > 0 ? token.trim() : null;
  } catch {
    return null;
  }
}

export function saveAccessToken(token: string): void {
  try {
    localStorage.setItem(AUTH_STORAGE_KEYS.accessToken, token.trim());
  } catch {
    // ignore storage errors
  }
}

export function clearAccessToken(): void {
  try {
    localStorage.removeItem(AUTH_STORAGE_KEYS.accessToken);
  } catch {
    // ignore storage errors
  }
}
