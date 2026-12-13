import type { ValidationProblemDetails } from "../types/api";
import { ApiError } from "./errors";
import { platformFetch } from "./runtime";
import { loadAccessToken, loadApiBaseUrl } from "./storage";

export type HttpMethod = "GET" | "POST" | "PUT" | "DELETE" | "QUERY";

export interface ApiRequestOptions {
  method?: HttpMethod;
  body?: unknown;
  auth?: boolean;
  timeoutMs?: number;
  baseUrlOverride?: string;
  signal?: AbortSignal;
}

const DEFAULT_TIMEOUT_MS = 30_000;

let unauthorizedHandler: (() => void) | null = null;

export function setUnauthorizedHandler(handler: (() => void) | null): void {
  unauthorizedHandler = handler;
}

function buildUrl(path: string, baseUrlOverride?: string): string {
  const base = (baseUrlOverride ?? loadApiBaseUrl()).replace(/\/+$/g, "");
  const cleanPath = path.startsWith("/") ? path : `/${path}`;
  return `${base}${cleanPath}`;
}

function parseRetryAfter(response: Response): number | null {
  const header = response.headers.get("Retry-After");
  if (!header) {
    return null;
  }
  const seconds = Number.parseInt(header.trim(), 10);
  return Number.isFinite(seconds) && seconds > 0 ? seconds : null;
}

async function parseErrorResponse(response: Response): Promise<ApiError> {
  const retryAfterSeconds = response.status === 429 ? parseRetryAfter(response) : null;
  const contentType = response.headers.get("content-type") ?? "";

  if (contentType.includes("json")) {
    try {
      const problem = (await response.json()) as ValidationProblemDetails;
      return new ApiError({
        status: problem.status ?? response.status,
        code: problem.code ?? null,
        title: problem.title ?? `Ошибка HTTP ${response.status}`,
        detail: problem.detail ?? problem.title ?? `Ошибка запроса (HTTP ${response.status}).`,
        traceId: problem.traceId ?? null,
        errors: problem.errors ?? null,
        retryAfterSeconds
      });
    } catch {
      // fall through to generic error
    }
  }

  let rawText = "";
  try {
    rawText = (await response.text()).trim();
  } catch {
    // ignore
  }

  return new ApiError({
    status: response.status,
    title: `Ошибка HTTP ${response.status}`,
    detail: rawText && rawText.length < 300 ? rawText : `Запрос завершился ошибкой (HTTP ${response.status}).`,
    retryAfterSeconds
  });
}

export async function request<T>(path: string, options: ApiRequestOptions = {}): Promise<T> {
  const method = options.method ?? "GET";
  const auth = options.auth !== false;
  const timeoutMs = options.timeoutMs ?? DEFAULT_TIMEOUT_MS;
  const url = buildUrl(path, options.baseUrlOverride);

  const headers: Record<string, string> = {
    Accept: "application/json"
  };

  let bodyPayload: string | undefined;
  if (options.body !== undefined) {
    headers["Content-Type"] = "application/json";
    bodyPayload = JSON.stringify(options.body);
  }

  if (auth) {
    const token = loadAccessToken();
    if (token) {
      headers.Authorization = `Bearer ${token}`;
    }
  }

  const controller = new AbortController();
  const timeoutId = window.setTimeout(() => controller.abort(), timeoutMs);

  const externalSignal = options.signal;
  const onExternalAbort = () => controller.abort();
  if (externalSignal) {
    if (externalSignal.aborted) {
      window.clearTimeout(timeoutId);
      throw new ApiError({
        status: 0,
        title: "Запрос отменён",
        detail: "Запрос был отменён.",
        isNetworkError: true
      });
    }
    externalSignal.addEventListener("abort", onExternalAbort, { once: true });
  }

  try {
    const response = await platformFetch(url, {
      method,
      headers,
      body: bodyPayload,
      signal: controller.signal
    });

    if (!response.ok) {
      const apiError = await parseErrorResponse(response);
      if (auth && response.status === 401 && unauthorizedHandler) {
        unauthorizedHandler();
      }
      throw apiError;
    }

    if (response.status === 204) {
      return undefined as T;
    }

    const contentType = response.headers.get("content-type") ?? "";
    if (contentType.includes("json")) {
      return (await response.json()) as T;
    }

    const text = await response.text();
    return text as unknown as T;
  } catch (err) {
    if (err instanceof ApiError) {
      throw err;
    }

    if (err instanceof DOMException && err.name === "AbortError") {
      throw new ApiError({
        status: 0,
        title: "Таймаут запроса",
        detail: "Превышено время ожидания ответа от сервера Backend.",
        isNetworkError: true
      });
    }

    throw new ApiError({
      status: 0,
      title: "Ошибка сети",
      detail: "Не удалось подключиться к серверу NetScope. Проверьте адрес Backend и запущен ли сервер.",
      isNetworkError: true
    });
  } finally {
    window.clearTimeout(timeoutId);
    if (externalSignal) {
      externalSignal.removeEventListener("abort", onExternalAbort);
    }
  }
}

export const apiClient = {
  request,
  get: <T>(path: string, options?: Omit<ApiRequestOptions, "method" | "body">) =>
    request<T>(path, { ...options, method: "GET" }),
  post: <T>(path: string, body?: unknown, options?: Omit<ApiRequestOptions, "method" | "body">) =>
    request<T>(path, { ...options, method: "POST", body }),
  put: <T>(path: string, body?: unknown, options?: Omit<ApiRequestOptions, "method" | "body">) =>
    request<T>(path, { ...options, method: "PUT", body }),
  del: <T = void>(path: string, options?: Omit<ApiRequestOptions, "method" | "body">) =>
    request<T>(path, { ...options, method: "DELETE" }),
  query: <T>(path: string, body?: unknown, options?: Omit<ApiRequestOptions, "method" | "body">) =>
    request<T>(path, { ...options, method: "QUERY", body })
};
