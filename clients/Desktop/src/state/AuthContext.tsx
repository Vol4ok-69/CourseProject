import { createContext, useCallback, useContext, useEffect, useState } from "react";
import type { ReactNode } from "react";
import { setUnauthorizedHandler } from "../api/apiClient";
import * as authApi from "../api/authApi";
import { ApiError, formatApiError } from "../api/errors";
import {
  clearAccessToken,
  loadAccessToken,
  loadApiBaseUrl,
  saveAccessToken,
  saveApiBaseUrl
} from "../api/storage";
import type { UserDto } from "../types/api";
import { useToast } from "./ToastContext";

export type AuthStatus = "checking" | "authenticated" | "unauthenticated" | "connection_error";

interface AuthContextValue {
  status: AuthStatus;
  user: UserDto | null;
  token: string | null;
  apiBaseUrl: string;
  connectionError: string | null;
  isAdmin: boolean;
  login: (username: string, password: string) => Promise<void>;
  register: (username: string, password: string) => Promise<void>;
  logout: () => void;
  refreshUser: () => Promise<void>;
  updateAccessToken: (newToken: string) => void;
  updateApiBaseUrl: (nextUrl: string) => string;
}

const AuthContext = createContext<AuthContextValue | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const { toast } = useToast();

  const [status, setStatus] = useState<AuthStatus>(() => (loadAccessToken() ? "checking" : "unauthenticated"));
  const [user, setUser] = useState<UserDto | null>(null);
  const [token, setToken] = useState<string | null>(() => loadAccessToken());
  const [apiBaseUrl, setApiBaseUrl] = useState<string>(() => loadApiBaseUrl());
  const [connectionError, setConnectionError] = useState<string | null>(null);

  const logout = useCallback(() => {
    clearAccessToken();
    setToken(null);
    setUser(null);
    setConnectionError(null);
    setStatus("unauthenticated");
  }, []);

  useEffect(() => {
    setUnauthorizedHandler(() => {
      clearAccessToken();
      setToken(null);
      setUser(null);
      setConnectionError(null);
      setStatus("unauthenticated");
      toast("Сессия истекла. Войдите снова.");
    });

    return () => {
      setUnauthorizedHandler(null);
    };
  }, [toast]);

  const refreshUser = useCallback(async () => {
    const currentToken = loadAccessToken();
    if (!currentToken) {
      setToken(null);
      setUser(null);
      setConnectionError(null);
      setStatus("unauthenticated");
      return;
    }

    setStatus("checking");
    setConnectionError(null);

    try {
      const me = await authApi.getCurrentUser();
      setToken(currentToken);
      setUser(me);
      setStatus("authenticated");
    } catch (err) {
      if (err instanceof ApiError && err.status === 401) {
        clearAccessToken();
        setToken(null);
        setUser(null);
        setConnectionError(null);
        setStatus("unauthenticated");
        return;
      }

      // При сетевой ошибке сохраняем токен, чтобы пользователь мог нажать «Повторить».
      setConnectionError(formatApiError(err));
      setStatus("connection_error");
    }
  }, []);

  useEffect(() => {
    if (loadAccessToken()) {
      void refreshUser();
    }
  }, [refreshUser]);

  const handleAuthSuccess = useCallback(async (accessToken: string) => {
    saveAccessToken(accessToken);
    setToken(accessToken);
    setConnectionError(null);

    try {
      const me = await authApi.getCurrentUser();
      setUser(me);
      setStatus("authenticated");
    } catch (err) {
      if (err instanceof ApiError && err.status === 401) {
        clearAccessToken();
        setToken(null);
        setUser(null);
        setStatus("unauthenticated");
      }
      throw err;
    }
  }, []);

  const login = useCallback(async (username: string, password: string) => {
    const res = await authApi.login({ username, password });
    await handleAuthSuccess(res.accessToken);
  }, [handleAuthSuccess]);

  const register = useCallback(async (username: string, password: string) => {
    const res = await authApi.register({ username, password });
    await handleAuthSuccess(res.accessToken);
  }, [handleAuthSuccess]);

  const updateAccessToken = useCallback((newToken: string) => {
    saveAccessToken(newToken);
    setToken(newToken);
  }, []);

  const updateApiBaseUrl = useCallback((nextUrl: string) => {
    const normalized = saveApiBaseUrl(nextUrl);
    setApiBaseUrl(normalized);
    return normalized;
  }, []);

  return (
    <AuthContext.Provider
      value={{
        status,
        user,
        token,
        apiBaseUrl,
        connectionError,
        isAdmin: user?.roleName === "Admin",
        login,
        register,
        logout,
        refreshUser,
        updateAccessToken,
        updateApiBaseUrl
      }}
    >
      {children}
    </AuthContext.Provider>
  );
}

export function useAuth(): AuthContextValue {
  const ctx = useContext(AuthContext);
  if (!ctx) {
    throw new Error("useAuth must be used inside AuthProvider.");
  }
  return ctx;
}
