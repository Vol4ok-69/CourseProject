import type {
  AuthResponseDto,
  ChangePasswordDto,
  ChangeUsernameDto,
  LoginDto,
  RegisterDto,
  UserDto
} from "../types/api";
import { apiClient } from "./apiClient";
import { ApiError } from "./errors";
import { normalizeApiBaseUrl } from "./storage";

export interface HealthCheckResult {
  ok: boolean;
  status: number;
  message: string;
}

export async function checkHealth(baseUrl?: string): Promise<HealthCheckResult> {
  const normalized = baseUrl !== undefined ? normalizeApiBaseUrl(baseUrl) : undefined;
  if (baseUrl !== undefined && !normalized) {
    return {
      ok: false,
      status: 0,
      message: "Некорректный формат URL (ожидается http:// или https://)."
    };
  }

  try {
    await apiClient.get<string>("/health", {
      auth: false,
      timeoutMs: 8000,
      baseUrlOverride: normalized ?? undefined
    });
    return {
      ok: true,
      status: 200,
      message: "Сервер доступен (Healthy)."
    };
  } catch (err) {
    if (err instanceof ApiError) {
      if (err.status === 503) {
        return {
          ok: false,
          status: 503,
          message: "Сервер ответил 503 Service Unavailable (проверьте БД PostgreSQL)."
        };
      }
      return {
        ok: false,
        status: err.status,
        message: err.detail || "Сервер недоступен."
      };
    }
    return {
      ok: false,
      status: 0,
      message: "Не удалось подключиться к серверу."
    };
  }
}

export function login(dto: LoginDto): Promise<AuthResponseDto> {
  return apiClient.post<AuthResponseDto>("/api/auth/login", dto, { auth: false });
}

export function register(dto: RegisterDto): Promise<AuthResponseDto> {
  return apiClient.post<AuthResponseDto>("/api/auth/register", dto, { auth: false });
}

export function getCurrentUser(): Promise<UserDto> {
  return apiClient.get<UserDto>("/api/auth/me");
}

export function changeUsername(dto: ChangeUsernameDto): Promise<AuthResponseDto> {
  return apiClient.put<AuthResponseDto>("/api/auth/me/username", dto);
}

export function changePassword(dto: ChangePasswordDto): Promise<AuthResponseDto> {
  return apiClient.put<AuthResponseDto>("/api/auth/me/password", dto);
}
