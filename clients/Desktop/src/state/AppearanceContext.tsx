import { createContext, useContext, useEffect, useState } from "react";
import type { ReactNode } from "react";
import type { AccentPreference, DensityMode, ResolvedTheme, ThemeMode } from "../types/ui";
import {
  applyAppearanceToDocument,
  getSystemTheme,
  loadAccentPreference,
  loadDensityMode,
  loadThemeMode,
  saveAccentPreference,
  saveDensityMode,
  saveThemeMode
} from "../utils/appearance";

interface AppearanceContextValue {
  themeMode: ThemeMode;
  resolvedTheme: ResolvedTheme;
  accent: AccentPreference;
  density: DensityMode;
  setThemeMode: (mode: ThemeMode) => void;
  setAccent: (preference: AccentPreference) => void;
  setDensity: (mode: DensityMode) => void;
}

const AppearanceContext = createContext<AppearanceContextValue | null>(null);

export function AppearanceProvider({ children }: { children: ReactNode }) {
  const [themeMode, setThemeModeState] = useState<ThemeMode>(loadThemeMode);
  const [systemTheme, setSystemTheme] = useState<ResolvedTheme>(getSystemTheme);
  const [accent, setAccentState] = useState<AccentPreference>(loadAccentPreference);
  const [density, setDensityState] = useState<DensityMode>(loadDensityMode);

  const resolvedTheme: ResolvedTheme = themeMode === "system" ? systemTheme : themeMode;

  useEffect(() => {
    const media = window.matchMedia("(prefers-color-scheme: dark)");
    const handleChange = (e: MediaQueryListEvent) => setSystemTheme(e.matches ? "dark" : "light");
    setSystemTheme(media.matches ? "dark" : "light");
    media.addEventListener("change", handleChange);
    return () => media.removeEventListener("change", handleChange);
  }, []);

  useEffect(() => {
    saveThemeMode(themeMode);
    saveAccentPreference(accent);
    saveDensityMode(density);
    applyAppearanceToDocument(resolvedTheme, accent, density);
  }, [themeMode, resolvedTheme, accent, density]);

  return (
    <AppearanceContext.Provider
      value={{
        themeMode,
        resolvedTheme,
        accent,
        density,
        setThemeMode: setThemeModeState,
        setAccent: setAccentState,
        setDensity: setDensityState
      }}
    >
      {children}
    </AppearanceContext.Provider>
  );
}

export function useAppearance(): AppearanceContextValue {
  const ctx = useContext(AppearanceContext);
  if (!ctx) {
    throw new Error("useAppearance must be used inside AppearanceProvider.");
  }
  return ctx;
}
