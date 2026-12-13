import { AlertCircle, Check, CheckCircle2, Loader2, Monitor, Moon, RotateCcw, Server, Sun } from "lucide-react";
import { useEffect, useState } from "react";
import { checkHealth } from "../api/authApi";
import type { HealthCheckResult } from "../api/authApi";
import { normalizeApiBaseUrl } from "../api/storage";
import logoFull from "../assets/netscope-logo-full.svg";
import { PageHeader } from "../components/PageHeader";
import { SeverityBadge } from "../components/SeverityBadge";
import { useAppearance } from "../state/AppearanceContext";
import { useAuth } from "../state/AuthContext";
import { useToast } from "../state/ToastContext";
import { ACCENT_PRESETS, DEFAULT_ACCENT, getContrastText, normalizeHex, resolveAccentHex } from "../utils/appearance";

export function SettingsPage() {
  const { themeMode, resolvedTheme, accent, density, setThemeMode, setAccent, setDensity } = useAppearance();
  const { apiBaseUrl, updateApiBaseUrl } = useAuth();
  const { toast } = useToast();
  const activeHex = resolveAccentHex(accent, resolvedTheme);
  const [hexInput, setHexInput] = useState(activeHex);
  const [previewToggle, setPreviewToggle] = useState(true);
  const [urlInput, setUrlInput] = useState(apiBaseUrl);
  const [healthResult, setHealthResult] = useState<HealthCheckResult | null>(null);
  const [checkingHealth, setCheckingHealth] = useState(false);

  useEffect(() => {
    setHexInput(activeHex);
  }, [activeHex]);

  useEffect(() => {
    setUrlInput(apiBaseUrl);
  }, [apiBaseUrl]);

  const handleSaveApiUrl = () => {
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

  const handleHexChange = (raw: string) => {
    setHexInput(raw);
    const normalized = normalizeHex(raw);
    if (normalized) {
      setAccent({ mode: "custom", hex: normalized });
    }
  };

  return (
    <>
      <PageHeader title="Настройки" description="Настройте внешний вид приложения." />
      <div className="settings-stack">
        <section className="standard-panel settings-card">
          <h3><Server size={15} style={{ verticalAlign: "-2px", marginRight: 6 }} />Подключение к серверу</h3>
          <p>Базовый URL REST API Backend для всех запросов Desktop-клиента.</p>
          <div className="auth-server-row">
            <input
              className="field mono"
              type="text"
              value={urlInput}
              onChange={(e) => setUrlInput(e.target.value)}
              placeholder="http://localhost:5000"
              aria-label="API Base URL"
            />
            <button type="button" className="gh-button" onClick={handleSaveApiUrl}>
              Сохранить
            </button>
            <button type="button" className="gh-button" onClick={handleCheckHealth} disabled={checkingHealth}>
              {checkingHealth ? <Loader2 size={13} className="spin" /> : "Проверить (/health)"}
            </button>
          </div>
          {healthResult && (
            <div className={`health-pill ${healthResult.ok ? "ok" : "fail"}`} style={{ marginTop: 10 }}>
              {healthResult.ok ? <CheckCircle2 size={13} /> : <AlertCircle size={13} />}
              <span>{healthResult.message}</span>
            </div>
          )}
        </section>

        <section className="standard-panel settings-card">
          <h3>Тема интерфейса</h3>
          <p>
            Выберите тему интерфейса. В системном режиме тема автоматически следует настройкам ОС (сейчас: {resolvedTheme === "dark" ? "тёмная" : "светлая"}).
          </p>
          <div className="theme-options">
            <button className={themeMode === "system" ? "chosen" : ""} onClick={() => setThemeMode("system")}>
              <Monitor size={17} /> Системная
            </button>
            <button className={themeMode === "light" ? "chosen" : ""} onClick={() => setThemeMode("light")}>
              <Sun size={17} /> Светлая
            </button>
            <button className={themeMode === "dark" ? "chosen" : ""} onClick={() => setThemeMode("dark")}>
              <Moon size={17} /> Тёмная
            </button>
          </div>
        </section>

        <section className="standard-panel settings-card">
          <h3>Акцентный цвет</h3>
          <p>
            Выберите один из готовых акцентов или укажите собственный HEX-цвет. Семантические цвета уровней критичности остаются независимыми.
          </p>
          <div className="accent-swatches">
            {ACCENT_PRESETS.map((preset) => {
              const color = preset[resolvedTheme];
              const isSelected = accent.mode === "preset" && accent.id === preset.id;
              return (
                <button
                  key={preset.id}
                  type="button"
                  className={`accent-swatch ${isSelected ? "selected" : ""}`}
                  style={{ background: color, color: getContrastText(color) }}
                  onClick={() => setAccent({ mode: "preset", id: preset.id })}
                  title={preset.label}
                  aria-label={preset.label}
                >
                  {isSelected && <Check size={14} />}
                </button>
              );
            })}
          </div>
          <div className="accent-custom-row">
            <input
              type="color"
              className="accent-color-picker"
              value={activeHex}
              onChange={(e) => handleHexChange(e.target.value)}
              aria-label="Выбор пользовательского цвета"
            />
            <input
              type="text"
              className="field accent-hex-input mono"
              value={hexInput}
              onChange={(e) => handleHexChange(e.target.value)}
              placeholder="#0969da"
              maxLength={7}
              aria-label="HEX-код акцентного цвета"
            />
            <button
              type="button"
              className="gh-button"
              onClick={() => setAccent(DEFAULT_ACCENT)}
              disabled={accent.mode === "preset" && accent.id === "blue"}
            >
              <RotateCcw size={13} /> Сбросить
            </button>
          </div>
        </section>

        <section className="standard-panel settings-card">
          <h3>Плотность интерфейса</h3>
          <p>Уменьшает отступы в таблицах и списках, чтобы уместить больше данных на экране.</p>
          <div className="theme-options">
            <button className={density === "comfortable" ? "chosen" : ""} onClick={() => setDensity("comfortable")}>
              Стандартная
            </button>
            <button className={density === "compact" ? "chosen" : ""} onClick={() => setDensity("compact")}>
              Компактная
            </button>
          </div>
        </section>

        <section className="standard-panel settings-card">
          <h3>Предпросмотр</h3>
          <p>Акцент применяется к интерактивным элементам, а уровни критичности сохраняют свою семантику.</p>
          <div className="appearance-preview">
            <div className="preview-controls">
              <button type="button" className="gh-button primary">Основное действие</button>
              <button
                type="button"
                className={`switch ${previewToggle ? "on" : ""}`}
                onClick={() => setPreviewToggle((v) => !v)}
                aria-label="Предпросмотр переключателя"
              >
                <i />
              </button>
              <span className="preview-tab active">Активная вкладка</span>
            </div>
            <div className="preview-badges">
              <SeverityBadge value="Critical" />
              <SeverityBadge value="Error" />
              <SeverityBadge value="Warning" />
              <SeverityBadge value="Info" />
            </div>
          </div>
        </section>

        <section className="standard-panel settings-card">
          <img src={logoFull} alt="NetScope" className="brand-logo-full" />
          <p style={{ marginTop: 10, marginBottom: 0 }}>
            NetScope Desktop · Демонстрационный каркас настольного клиента (Tauri v2).
          </p>
        </section>
      </div>
    </>
  );
}
