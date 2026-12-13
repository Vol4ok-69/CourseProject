import type { Severity } from "./api";

export type Page = "overview" | "projects" | "analyses" | "rules" | "account" | "users" | "settings";
export type ProjectTab = "analyses" | "commits" | "rules";
export type ThemeMode = "system" | "light" | "dark";
export type ResolvedTheme = "light" | "dark";
export type DensityMode = "comfortable" | "compact";

export type AccentPresetId = "blue" | "emerald" | "purple" | "orange" | "rose" | "teal";

export type AccentPreference =
  | { mode: "preset"; id: AccentPresetId }
  | { mode: "custom"; hex: string };

// Демонстрационные view-model типы для Stage 1 (до подключения живого API на этапах 2–6).
export type DemoProject = {
  id: number;
  name: string;
  repo: string;
  language: string;
  updated: string;
  analyses: number;
  findings: number;
  status: string;
  branch: string;
  description: string;
  visibility: "Private" | "Public";
};

export type DemoFinding = {
  id: string;
  project: string;
  analysisId: number;
  rule: string;
  title: string;
  severity: Severity;
  analyzer: string;
  file: string;
  line: number;
  description: string;
};

export type DemoAnalysisItem = {
  id: number;
  project: string;
  commit: string;
  message: string;
  date: string;
  status: string;
  findings: number;
  duration: string;
};

export type DemoRuleItem = {
  id: string;
  name: string;
  analyzer: string;
  severity: Severity;
};

export type DemoUserItem = {
  name: string;
  login: string;
  role: "Admin" | "User";
};
