export interface ApiErrorInit {
  status: number;
  code?: string | null;
  title?: string;
  detail?: string;
  traceId?: string | null;
  errors?: Record<string, string[]> | null;
  retryAfterSeconds?: number | null;
  isNetworkError?: boolean;
}

export class ApiError extends Error {
  readonly status: number;
  readonly code: string | null;
  readonly title: string;
  readonly detail: string;
  readonly traceId: string | null;
  readonly errors: Record<string, string[]> | null;
  readonly retryAfterSeconds: number | null;
  readonly isNetworkError: boolean;

  constructor(init: ApiErrorInit) {
    const detail = init.detail ?? init.title ?? `Ошибка запроса (HTTP ${init.status})`;
    super(detail);
    this.name = "ApiError";
    this.status = init.status;
    this.code = init.code ?? null;
    this.title = init.title ?? "Ошибка API";
    this.detail = detail;
    this.traceId = init.traceId ?? null;
    this.errors = init.errors ?? null;
    this.retryAfterSeconds = init.retryAfterSeconds ?? null;
    this.isNetworkError = init.isNetworkError ?? false;
  }
}

export function formatApiError(err: unknown): string {
  if (err instanceof ApiError) {
    if (err.isNetworkError) {
      return err.detail || "Не удалось подключиться к серверу NetScope. Проверьте адрес Backend и сетевое соединение.";
    }

    if (err.code === "INVALID_CREDENTIALS") {
      return "Неверное имя пользователя или пароль.";
    }

    if (err.code === "USERNAME_ALREADY_EXISTS") {
      return "Пользователь с таким именем уже существует.";
    }

    if (err.code === "ANALYSIS_NOT_COMPLETED") {
      return "Один или оба сравниваемых анализа ещё не завершены. Выберите анализы со статусом Completed.";
    }

    if (err.code === "RATE_LIMIT_EXCEEDED" || err.status === 429) {
      if (err.retryAfterSeconds && err.retryAfterSeconds > 0) {
        return `Слишком много запросов. Повторите попытку через ${err.retryAfterSeconds} сек.`;
      }
      return "Слишком много запросов. Повторите попытку чуть позже.";
    }

    if (err.code === "VALIDATION_FAILED" && err.errors) {
      const messages = Object.values(err.errors).flat().filter(Boolean);
      if (messages.length > 0) {
        return messages.join(" ");
      }
    }

    if (err.errors) {
      const messages = Object.values(err.errors).flat().filter(Boolean);
      if (messages.length > 0) {
        return messages.join(" ");
      }
    }

    if (err.detail) {
      return err.detail;
    }

    return err.title || `Ошибка API (HTTP ${err.status}).`;
  }

  if (err instanceof Error) {
    return err.message || "Произошла непредвиденная ошибка.";
  }

  return "Произошла непредвиденная ошибка.";
}
