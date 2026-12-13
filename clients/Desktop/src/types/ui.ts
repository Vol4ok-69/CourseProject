export type Page = "overview" | "projects" | "analyses" | "rules" | "account" | "users" | "settings";
export type ProjectTab = "analyses" | "commits" | "rules";
export type ThemeMode = "system" | "light" | "dark";
export type ResolvedTheme = "light" | "dark";
export type DensityMode = "comfortable" | "compact";

export type AccentPresetId = "blue" | "emerald" | "purple" | "orange" | "rose" | "teal";

export type AccentPreference =
  | { mode: "preset"; id: AccentPresetId }
  | { mode: "custom"; hex: string };
