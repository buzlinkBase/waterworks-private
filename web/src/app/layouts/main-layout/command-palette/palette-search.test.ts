import { describe, expect, it } from "vitest";
import { WATERWORKS_NAV } from "../navigation";
import { collectPalettePages, searchPalettePages } from "./palette-search";

const pages = collectPalettePages(WATERWORKS_NAV);

describe("palette search", () => {
  it("lists every page of the menu with its group, and none for the flat first group", () => {
    expect(pages.find((p) => p.path === "/charges")).toMatchObject({ label: "Charges", breadcrumb: "1 · Setup" });
    expect(pages.find((p) => p.path === "/dashboard")?.breadcrumb).toBe("");
    expect(pages).toHaveLength(WATERWORKS_NAV.flatMap((g) => g.items).length);
  });

  it("returns the first pages for an empty query", () => {
    expect(searchPalettePages(pages, "  ", 3)).toHaveLength(3);
  });

  it("needs every word to match, label matches first", () => {
    expect(searchPalettePages(pages, "bill run")[0].path).toBe("/billing/runs");
    expect(searchPalettePages(pages, "setup rates").map((p) => p.path)).toContain("/rates");
    expect(searchPalettePages(pages, "zzzz")).toEqual([]);
  });

  it("finds a page by its group", () => {
    expect(searchPalettePages(pages, "payments", 20).map((p) => p.path)).toContain("/cashiering/counter");
  });
});
