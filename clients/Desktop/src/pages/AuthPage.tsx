import { AlertCircle, CheckCircle2, Loader2, Moon, Server, Sun } from "lucide-react";
import { useState } from "react";
import type { FormEvent } from "react";
import { checkHealth } from "../api/authApi";
import type { HealthCheckResult } from "../api/authApi";
import { formatApiError } from "../api/errors";
import { normalizeApiBaseUrl } from "../api/storage";
import logoFull from "../assets/netscope-logo-full.svg";
import { useAppearance } from "../state/AppearanceContext";
import { useAuth } from "../state/AuthContext";
import { useToast } from "../state/ToastContext";

type AuthMode = "login" | "register";

export function AuthPage() {
  const { resolvedTheme, setThemeMode } = useAppearance();
  const { apiBaseUrl, login, register, updateApiBaseUrl } = useAuth();
  const { toast } = useToast();

  const [mode, setMode] = useState<AuthMode>("login");
  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const [urlInput, setUrlInput] = useState(apiBaseUrl);
  const [healthResult, setHealthResult] = useState<HealthCheckResult | null>(null);
  const [checkingHealth, setCheckingHealth] = useState(false);

  const handleModeChange = (next: AuthMode) => {
    setMode(next);
    setError(null);
  };

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);

    const trimmedUser = username.trim();
    if (!trimmedUser || !password) {
      setError("Введите имя пользователя и пароль.");
      return;
    }

    if (mode === "register") {
      if (trimmedUser.length < 3 || trimmedUser.length > 50) {
        setError("Имя пользователя должно содержать от 3 до 50 символов.");
        return;
      }
      if (password.length < 6) {
        setError("Пароль должен содержать минимум 6 символов.");
        return;
      }
      if (password !== confirmPassword) {
        setError("Пароли не совпадают.");
        return;
      }
    }

    setSubmitting(true);
    try {
      if (mode === "login") {
        await login(trimmedUser, password);
      } else {
        await register(trimmedUser, password);
      }
    } catch (err) {
      setError(formatApiError(err));
    } finally {
      setSubmitting(false);
    }
  };

  const handleSaveUrl = () => {
    const normalized = normalizeApiBaseUrl(urlInput);
    if (!normalized) {
      setHealthResult({ ok: false, status: 0, message: "Некорректный URL (ожидается http:// или https://)." });
      return;
    }
    updateApiBaseUrl(normalized);
    setUrlInput(normalized);
    toast("Адрес сервера Backend сохранён.");
  };

  const handleCheckHealth = async () => {
    setCheckingHealth(true);
    const res = await checkHealth(urlInput);
    setHealthResult(res);
    setCheckingHealth(false);
  };

  return (
    <div className="auth-shell">
      <button
        type="button"
        className="header-icon auth-theme-toggle"
        onClick={() => setThemeMode(resolvedTheme === "light" ? "dark" : "light")}
        title={resolvedTheme === "light" ? "Тёмная тема" : "Светлая тема"}
        aria-label="Переключить тему"
      >
        {resolvedTheme === "light" ? <Moon size={18} /> : <Sun size={18} />}
      </button>

      <div className="auth-card standard-panel">
        <div className="auth-brand">
          <img src={logoFull} alt="NetScope" className="brand-logo-full" />
          <p>Статический анализ C# и схем EF Core</p>
        </div>

        <div className="auth-tabs" role="tablist">
          <button
            type="button"
            role="tab"
            aria-selected={mode === "login"}
            className={mode === "login" ? "active" : ""}
            onClick={() => handleModeChange("login")}
          >
            Вход
          </button>
          <button
            type="button"
            role="tab"
            aria-selected={mode === "register"}
            className={mode === "register" ? "active" : ""}
            onClick={() => handleModeChange("register")}
          >
            Регистрация
          </button>
        </div>

        <form className="auth-form" onSubmit={handleSubmit}>
          {error && (
            <div className="alert-error" role="alert">
              <AlertCircle size={15} />
              <span>{error}</span>
            </div>
          )}

          <label>
            Имя пользователя
            <input
              className="field"
              type="text"
              autoComplete="username"
              value={username}
              onChange={(e) => setUsername(e.target.value)}
              placeholder="Введите логин"
              disabled={submitting}
            />
          </label>

          <label>
            Пароль
            <input
              className="field"
              type="password"
              autoComplete={mode === "login" ? "current-password" : "new-password"}
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              placeholder="Введите пароль"
              disabled={submitting}
            />
          </label>

          {mode === "register" && (
            <label>
              Подтвердите пароль
              <input
                className="field"
                type="password"
                autoComplete="new-password"
                value={confirmPassword}
                onChange={(e) => setConfirmPassword(e.target.value)}
                placeholder="Повторите пароль"
                disabled={submitting}
              />
            </label>
          )}

          <button type="submit" className="gh-button primary full" disabled={submitting}>
            {submitting && <Loader2 size={14} className="spin" />}
            {mode === "login" ? "Войти" : "Создать аккаунт"}
          </button>
        </form>

        <div className="auth-server-box">
          <div className="auth-server-head">
            <Server size={14} />
            <b>Сервер Backend</b>
          </div>
          <div className="auth-server-row">
            <input
              className="field mono"
              type="text"
              value={urlInput}
              onChange={(e) => setUrlInput(e.target.value)}
              placeholder="http://localhost:5000"
              aria-label="API Base URL"
            />
            <button type="button" className="gh-button" onClick={handleSaveUrl}>
              Сохранить
            </button>
            <button type="button" className="gh-button" onClick={handleCheckHealth} disabled={checkingHealth}>
              {checkingHealth ? <Loader2 size={13} className="spin" /> : "Проверить"}
            </button>
          </div>
          {healthResult && (
            <div className={`health-pill ${healthResult.ok ? "ok" : "fail"}`}>
              {healthResult.ok ? <CheckCircle2 size={13} /> : <AlertCircle size={13} />}
              <span>{healthResult.message}</span>
            </div>
          )}
        </div>
      </div>
    </div>
  );
}
