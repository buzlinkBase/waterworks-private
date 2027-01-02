import { describe, expect, it } from "vitest";
import { WATERWORKS_NAV } from "@/app/layouts/main-layout/navigation";
import { findImportKind } from "@/app/modules/import/constants/import-kinds";
import { HELP_AUDIENCES, articleForPath, searchArticles, visibleArticles } from "../services/help-registry";
import { HELP_ARTICLES } from ".";

const pages = WATERWORKS_NAV.flatMap((g) => g.items).map((i) => i.path);
const isPage = (to: string) => pages.some((p) => to === p || to.startsWith(`${p}/`)) || to === "/help" || findImportKind(to.replace("/import/", "")) !== undefined;
// A guide's screen path may cover several pages (/readings covers /readings/entry and /readings/review), or be one section of a page (/settings/bill-layout).
const coversPage = (path: string) => pages.some((p) => p === path || p.startsWith(`${path}/`) || path.startsWith(`${p}/`)) || ["/home", "/import"].includes(path);

describe("the help content", () => {
  it("gives every guide a unique id, a known audience and some content", () => {
    const ids = HELP_ARTICLES.map((a) => a.id);
    expect(new Set(ids).size).toBe(ids.length);
    const audiences = HELP_AUDIENCES.map((a) => a.key);
    for (const a of HELP_ARTICLES) {
      expect(audiences, a.id).toContain(a.audience);
      expect(a.sections.length, a.id).toBeGreaterThan(0);
    }
  });

  it("only names guides to read next that exist", () => {
    const ids = new Set(HELP_ARTICLES.map((a) => a.id));
    for (const a of HELP_ARTICLES) for (const r of a.related ?? []) expect(ids.has(r), `${a.id} → ${r}`).toBe(true);
  });

  it("links only to pages of the menu", () => {
    for (const a of HELP_ARTICLES) {
      for (const p of a.paths ?? []) expect(coversPage(p), `${a.id} path ${p}`).toBe(true);
      for (const s of a.sections) for (const step of s.steps ?? []) if (step.link) expect(isPage(step.link.to), `${a.id} link ${step.link.to}`).toBe(true);
    }
  });

  it("opens the guide for a screen, and finds guides by words", () => {
    expect(articleForPath(HELP_ARTICLES, "/charges/penalties")?.id).toBe("setup-charges");
    expect(articleForPath(HELP_ARTICLES, "/settings/bill-layout")?.id).toBe("setup-bill-layout");
    expect(articleForPath(HELP_ARTICLES, "/settings/aging")?.id).toBe("setup-settings");
    expect(articleForPath(HELP_ARTICLES, "/billing/cycle")?.id).toBe("bill-cycle");
    expect(articleForPath(HELP_ARTICLES, "/settings/repairs")?.id).toBe("setup-repairs");
    expect(articleForPath(HELP_ARTICLES, "/master-data/crews")?.id).toBe("setup-repairs");
    expect(articleForPath(HELP_ARTICLES, "/maintenance/schedules")?.id).toBe("preventive-maintenance");
    expect(articleForPath(HELP_ARTICLES, "/readings/entry")?.id).toBe("readings");
    expect(searchArticles(HELP_ARTICLES, "senior pwd")[0].id).toBeDefined();
    expect(searchArticles(HELP_ARTICLES, "fee schedule code").map((a) => a.id)).toContain("setup-charges");
  });

  it("shows a cashier only what their role can open", () => {
    const cashier = visibleArticles(HELP_ARTICLES, (...codes) => codes.some((c) => c.startsWith("waterworks:Cashiering")));
    expect(cashier.map((a) => a.id)).toEqual(expect.arrayContaining(["welcome", "cashiering"]));
    expect(cashier.map((a) => a.id)).not.toContain("setup-rates");
  });
});
