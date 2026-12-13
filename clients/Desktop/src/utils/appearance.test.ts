import { describe, expect, it } from "vitest";
import {
  applyAppearanceToDocument,
  getContrastText,
  normalizeHex,
  resolveAccentHex
} from "./appearance";

describe("normalizeHex", () => {
  it("normalizes valid 6-digit hex strings with or without leading #", () => {
    expect(normalizeHex("#0969DA")).toBe("#0969da");
    expect(normalizeHex("2DD4BF")).toBe("#2dd4bf");
    expect(normalizeHex("  #aAbBcC  ")).toBe("#aabbcc");
  });

  it("rejects invalid hex values", () => {
    expect(normalizeHex("")).toBeNull();
    expect(normalizeHex("#fff")).toBeNull();
    expect(normalizeHex("#gggggg")).toBeNull();
    expect(normalizeHex("blue")).toBeNull();
  });
});

describe("resolveAccentHex", () => {
  it("resolves preset hex colors for light and dark themes", () => {
    expect(resolveAccentHex({ mode: "preset", id: "blue" }, "light")).toBe("#0969da");
    expect(resolveAccentHex({ mode: "preset", id: "blue" }, "dark")).toBe("#2f81f7");
    expect(resolveAccentHex({ mode: "preset", id: "teal" }, "dark")).toBe("#2dd4bf");
  });

  it("resolves custom hex colors and falls back to blue when invalid", () => {
    expect(resolveAccentHex({ mode: "custom", hex: "ABCDEF" }, "light")).toBe("#abcdef");
    expect(resolveAccentHex({ mode: "custom", hex: "invalid" }, "light")).toBe("#0969da");
    expect(resolveAccentHex({ mode: "custom", hex: "invalid" }, "dark")).toBe("#2f81f7");
  });

  it("falls back to blue for an unknown preset id", () => {
    expect(resolveAccentHex({ mode: "preset", id: "unknown" as never }, "light")).toBe("#0969da");
  });
});

describe("getContrastText", () => {
  it("chooses white text for dark accents and dark text for light accents", () => {
    expect(getContrastText("#0969da")).toBe("#ffffff");
    expect(getContrastText("#8250df")).toBe("#ffffff");
    expect(getContrastText("#2dd4bf")).toBe("#0d1117");
    expect(getContrastText("#facc15")).toBe("#0d1117");
  });
});

describe("applyAppearanceToDocument", () => {
  it("sets theme class, density attribute, and accent CSS variables", () => {
    applyAppearanceToDocument("dark", { mode: "preset", id: "teal" }, "compact");

    const root = document.documentElement;
    expect(root.classList.contains("dark")).toBe(true);
    expect(root.classList.contains("light")).toBe(false);
    expect(root.dataset.density).toBe("compact");
    expect(root.style.getPropertyValue("--accent")).toBe("#2dd4bf");
    expect(root.style.getPropertyValue("--tab-indicator")).toBe("#2dd4bf");
    expect(root.style.getPropertyValue("--accent-contrast")).toBe("#0d1117");
    expect(root.style.getPropertyValue("--accent-hover")).toMatch(/^#[0-9a-f]{6}$/);
    expect(root.style.getPropertyValue("--accent-soft")).toMatch(/^#[0-9a-f]{6}$/);
  });
});
