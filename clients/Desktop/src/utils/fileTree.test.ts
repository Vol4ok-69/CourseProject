import { describe, expect, it } from "vitest";
import {
  buildFileTree,
  collectAllFolderIds,
  filterFileTree,
  getNodeCheckState
} from "./fileTree";

describe("fileTree", () => {
  const sampleStats = [
    { filePath: "src\\Services\\AuthService.cs", count: 3 },
    { filePath: "src/Program.cs", count: 1 },
    { filePath: "tests/AuthTests.cs", count: 2 },
    { filePath: "README.md", count: 1 },
    { filePath: "", count: 1 }
  ];

  it("builds hierarchy from mixed slashes, sorts folders before files, and aggregates counts", () => {
    const tree = buildFileTree(sampleStats);

    expect(tree.map((n) => `${n.type}:${n.name}`)).toEqual([
      "folder:src",
      "folder:tests",
      "file:(без файла)",
      "file:README.md"
    ]);

    const srcNode = tree[0]!;
    expect(srcNode.id).toBe("src");
    expect(srcNode.findingsCount).toBe(4);
    expect(srcNode.filePaths).toEqual([
      "src\\Services\\AuthService.cs",
      "src/Program.cs"
    ]);
    expect(srcNode.children.map((c) => `${c.type}:${c.name}`)).toEqual([
      "folder:Services",
      "file:Program.cs"
    ]);

    const servicesNode = srcNode.children[0]!;
    expect(servicesNode.id).toBe("src/Services");
    expect(servicesNode.findingsCount).toBe(3);
    expect(servicesNode.children[0]?.fullPath).toBe("src\\Services\\AuthService.cs");

    expect(collectAllFolderIds(tree)).toEqual(["src", "src/Services", "tests"]);
  });

  it("computes checked, unchecked, and indeterminate states", () => {
    const tree = buildFileTree(sampleStats);
    const srcNode = tree[0]!;

    expect(
      getNodeCheckState(
        srcNode,
        new Set(["src\\Services\\AuthService.cs", "src/Program.cs"])
      )
    ).toBe("checked");

    expect(getNodeCheckState(srcNode, new Set(["src/Program.cs"]))).toBe("indeterminate");

    expect(getNodeCheckState(srcNode, new Set(["tests/AuthTests.cs"]))).toBe("unchecked");
  });

  it("filters by file name and folder name while preserving parent folders", () => {
    const tree = buildFileTree(sampleStats);

    const byFile = filterFileTree(tree, "AuthService");
    expect(byFile).toHaveLength(1);
    expect(byFile[0]?.id).toBe("src");
    expect(byFile[0]?.findingsCount).toBe(3);
    expect(byFile[0]?.children).toHaveLength(1);
    expect(byFile[0]?.children[0]?.id).toBe("src/Services");

    const byFolder = filterFileTree(tree, "tests");
    expect(byFolder).toHaveLength(1);
    expect(byFolder[0]?.id).toBe("tests");
    expect(byFolder[0]?.children).toHaveLength(1);
    expect(byFolder[0]?.children[0]?.name).toBe("AuthTests.cs");
  });
});
