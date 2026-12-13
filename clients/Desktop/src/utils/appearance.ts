import type {
  AccentPreference,
  AccentPresetId,
  DensityMode,
  ResolvedTheme,
  ThemeMode
} from "../types/ui";

export const STORAGE_KEYS = {
  theme: "netscope.theme",
  accent: "netscope.accent",
  density: "netscope.density"
} as const;

export interface AccentPreset {
  id: AccentPresetId;
  label: string;
  light: string;
  dark: string;
}

export const ACCENT_PRESETS: AccentPreset[] = [
  { id: "blue", label: "Синий", light: "#0969da", dark: "#2f81f7" },
  { id: "emerald", label: "Изумрудный", light: "#1a7f37", dark: "#3fb950" },
  { id: "purple", label: "Фиолетовый", light: "#8250df", dark: "#a371f7" },
  { id: "orange", label: "Оранжевый", light: "#bc4c00", dark: "#f0883e" },
  { id: "rose", label: "Малиновый", light: "#bf3989", dark: "#db61a2" },
  { id: "teal", label: "Бирюзовый", light: "#0e7490", dark: "#2dd4bf" }
];

export const DEFAULT_ACCENT: AccentPreference = { mode: "preset", id: "blue" };

const HEX_REGEX = /^#?[0-9a-fA-F]{6}$/;

export function normalizeHex(input: string): string | null {
  const trimmed = input.trim();
  if (!HEX_REGEX.test(trimmed)) {
    return null;
  }
  return (trimmed.startsWith("#") ? trimmed : `#${trimmed}`).toLowerCase();
}

export function resolveAccentHex(preference: AccentPreference, theme: ResolvedTheme): string {
  if (preference.mode === "custom") {
    return normalizeHex(preference.hex) ?? ACCENT_PRESETS[0][theme];
  }
  const preset = ACCENT_PRESETS.find((item) => item.id === preference.id) ?? ACCENT_PRESETS[0];
  return preset[theme];
}

function hexToRgb(hex: string): [number, number, number] {
  const clean = hex.replace("#", "");
  return [
    parseInt(clean.slice(0, 2), 16),
    parseInt(clean.slice(2, 4), 16),
    parseInt(clean.slice(4, 6), 16)
  ];
}

function channelToLinear(channel: number): number {
  const s = channel / 255;
  return s <= 0.03928 ? s / 12.92 : Math.pow((s + 0.055) / 1.055, 2.4);
}

/**
 * Рассчитывает относительную яркость по WCAG 2.1 и выбирает контрастный цвет текста.
 */
export function getContrastText(hex: string): "#ffffff" | "#0d1117" {
  const [r, g, b] = hexToRgb(hex);
  const luminance = 0.2126 * channelToLinear(r) + 0.7152 * channelToLinear(g) + 0.0722 * channelToLinear(b);
  const contrastWithWhite = 1.05 / (luminance + 0.05);
  const contrastWithDark = (luminance + 0.05) / (0.005 + 0.05);
  return contrastWithWhite >= contrastWithDark ? "#ffffff" : "#0d1117";
}

function mixHex(hex: string, targetHex: string, ratio: number): string {
  const [r1, g1, b1] = hexToRgb(hex);
  const [r2, g2, b2] = hexToRgb(targetHex);
  const r = Math.round(r1 + (r2 - r1) * ratio);
  const g = Math.round(g1 + (g2 - g1) * ratio);
  const b = Math.round(b1 + (b2 - b1) * ratio);
  return `#${r.toString(16).padStart(2, "0")}${g.toString(16).padStart(2, "0")}${b.toString(16).padStart(2, "0")}`;
}

export function loadThemeMode(): ThemeMode {
  try {
    const saved = localStorage.getItem(STORAGE_KEYS.theme);
    if (saved === "light" || saved === "dark" || saved === "system") {
      return saved;
    }
  } catch {
    // ignore storage errors
  }
  return "system";
}

export function saveThemeMode(mode: ThemeMode): void {
  try {
    localStorage.setItem(STORAGE_KEYS.theme, mode);
  } catch {
    // ignore storage errors
  }
}

export function getSystemTheme(): ResolvedTheme {
  if (typeof window !== "undefined" && window.matchMedia) {
    return window.matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light";
  }
  return "light";
}

export function loadAccentPreference(): AccentPreference {
  try {
    const raw = localStorage.getItem(STORAGE_KEYS.accent);
    if (!raw) {
      return DEFAULT_ACCENT;
    }
    const parsed = JSON.parse(raw) as Partial<AccentPreference>;
    if (parsed.mode === "preset" && ACCENT_PRESETS.some((p) => p.id === parsed.id)) {
      return { mode: "preset", id: parsed.id as AccentPresetId };
    }
    if (parsed.mode === "custom" && typeof parsed.hex === "string") {
      const normalized = normalizeHex(parsed.hex);
      if (normalized) {
        return { mode: "custom", hex: normalized };
      }
    }
  } catch {
    // ignore storage errors
  }
  return DEFAULT_ACCENT;
}

export function saveAccentPreference(preference: AccentPreference): void {
  try {
    localStorage.setItem(STORAGE_KEYS.accent, JSON.stringify(preference));
  } catch {
    // ignore storage errors
  }
}

export function loadDensityMode(): DensityMode {
  try {
    const saved = localStorage.getItem(STORAGE_KEYS.density);
    if (saved === "comfortable" || saved === "compact") {
      return saved;
    }
  } catch {
    // ignore storage errors
  }
  return "comfortable";
}

export function saveDensityMode(mode: DensityMode): void {
  try {
    localStorage.setItem(STORAGE_KEYS.density, mode);
  } catch {
    // ignore storage errors
  }
}

export function applyAppearanceToDocument(
  resolvedTheme: ResolvedTheme,
  accent: AccentPreference,
  density: DensityMode
): void {
  const root = document.documentElement;
  root.classList.remove("light", "dark");
  root.classList.add(resolvedTheme);
  root.dataset.density = density;

  const hex = resolveAccentHex(accent, resolvedTheme);
  const contrast = getContrastText(hex);
  const hover = resolvedTheme === "dark" ? mixHex(hex, "#ffffff", 0.14) : mixHex(hex, "#000000", 0.14);
  const soft = resolvedTheme === "dark" ? mixHex(hex, "#0d1117", 0.80) : mixHex(hex, "#ffffff", 0.87);

  root.style.setProperty("--accent", hex);
  root.style.setProperty("--accent-hover", hover);
  root.style.setProperty("--accent-soft", soft);
  root.style.setProperty("--accent-contrast", contrast);
  root.style.setProperty("--tab-indicator", hex);

  const meta = document.querySelector('meta[name="theme-color"]');
  if (meta) {
    meta.setAttribute("content", resolvedTheme === "dark" ? "#0d1117" : "#ffffff");
  }
}
