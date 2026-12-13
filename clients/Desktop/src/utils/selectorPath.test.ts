import { describe, expect, it } from "vitest";
import { buildGitHubFileUrl, encodeSelector } from "./selectorPath";

describe("encodeSelector", () => {
  it("returns positive Int32 IDs unchanged", () => {
    expect(encodeSelector("1")).toBe("1");
    expect(encodeSelector("42")).toBe("42");
    expect(encodeSelector("2147483647")).toBe("2147483647");
    expect(encodeSelector("  15  ")).toBe("15");
  });

  it("encodes non-positive integers, values > Int32.MaxValue, names, UTF-8, and URLs as sel_<base64url>", () => {
    const cases = [
      "0",
      "-5",
      "2147483648",
      "my-project",
      "Проект NetScope",
      "https://github.com/owner/repo"
    ];

    for (const input of cases) {
      const encoded = encodeSelector(input);
      expect(encoded.startsWith("sel_")).toBe(true);
      const payload = encoded.slice(4);
      expect(payload).not.toMatch(/[=+/]/);

      // Verify exact round-trip UTF-8 decoding
      const padded = payload.replace(/-/g, "+").replace(/_/g, "/");
      const base64 = padded.padEnd(Math.ceil(padded.length / 4) * 4, "=");
      const binary = atob(base64);
      const bytes = Uint8Array.from(binary, (c) => c.charCodeAt(0));
      const decoded = new TextDecoder().decode(bytes);
      expect(decoded).toBe(input.trim());
    }
  });

  it("throws on empty or whitespace selectors", () => {
    expect(() => encodeSelector("")).toThrow();
    expect(() => encodeSelector("   ")).toThrow();
  });
});

describe("buildGitHubFileUrl", () => {
  it("builds a GitHub blob URL with normalized path and line number", () => {
    expect(
      buildGitHubFileUrl(
        "https://github.com/owner/repo.git/",
        "abcdef123456",
        "\\src\\My Folder\\Program.cs",
        42
      )
    ).toBe("https://github.com/owner/repo/blob/abcdef123456/src/My%20Folder/Program.cs#L42");
  });

  it("omits line anchor when lineNumber is omitted or non-positive", () => {
    expect(buildGitHubFileUrl("https://github.com/owner/repo", "abc1234", "README.md")).toBe(
      "https://github.com/owner/repo/blob/abc1234/README.md"
    );
    expect(buildGitHubFileUrl("https://github.com/owner/repo", "abc1234", "README.md", 0)).toBe(
      "https://github.com/owner/repo/blob/abc1234/README.md"
    );
  });

  it("returns null when required arguments are empty", () => {
    expect(buildGitHubFileUrl("", "abc1234", "Program.cs", 1)).toBeNull();
    expect(buildGitHubFileUrl("https://github.com/owner/repo", "   ", "Program.cs", 1)).toBeNull();
    expect(buildGitHubFileUrl("https://github.com/owner/repo", "abc1234", "", 1)).toBeNull();
  });
});
