import { describe, expect, it } from "vitest";
import { canSeeNavItem, findNavItem, guidedSteps, nextGuidedStep, WATERWORKS_NAV, type NavItem } from "./navigation";

const item = (extra: Partial<NavItem>): NavItem => ({
  label: "x",
  path: "/x",
  icon: null,
  ...extra,
});

describe("canSeeNavItem", () => {
  it("shows an item with no permission to everyone", () => {
    expect(canSeeNavItem(item({}), () => false)).toBe(true);
  });

  it("shows an item with a permission only to someone holding it", () => {
    const needs = item({ permission: ["waterworks:Consumer:View"] });
    expect(canSeeNavItem(needs, (...codes) => codes.includes("waterworks:Consumer:View"))).toBe(true);
    expect(canSeeNavItem(needs, () => false)).toBe(false);
  });

  it("hides an item whose feature the plan lacks", () => {
    expect(canSeeNavItem(item({ feature: "waterworks.core" }), () => true, () => false)).toBe(false);
    expect(canSeeNavItem(item({ feature: "waterworks.core" }), () => true, () => true)).toBe(true);
  });
});

describe("the menu", () => {
  it("finds the item for a page and its sub-pages", () => {
    expect(findNavItem("/consumers")?.label).toBe("Consumers");
    expect(findNavItem("/consumers/new")?.label).toBe("Consumers");
    expect(findNavItem("/elsewhere")).toBeUndefined();
  });

  it("uses permission codes of the Water Works product only", () => {
    const codes = WATERWORKS_NAV.flatMap((g) => g.items).flatMap((i) => i.permission ?? []);
    expect(codes.every((c) => c.startsWith("waterworks:"))).toBe(true);
  });
});

describe("the menu's step-by-step order", () => {
  const paths = WATERWORKS_NAV.flatMap((g) => g.items).map((i) => i.path);

  it("lists each page once", () => {
    expect(new Set(paths).size).toBe(paths.length);
  });

  it("numbers the groups in the order a location is set up and run", () => {
    const numbered = WATERWORKS_NAV.map((g) => g.label).filter((l) => /^\d · /.test(l));
    expect(numbered.map((l) => Number(l[0]))).toEqual([1, 2, 3, 4, 5, 6, 7]);
    expect(numbered[0]).toBe("1 · Setup");
  });

  it("puts setup before consumers, readings before billing, and billing before payments", () => {
    const at = (p: string) => paths.indexOf(p);
    expect(at("/structure")).toBeLessThan(at("/rates"));
    expect(at("/rates")).toBeLessThan(at("/charges"));
    expect(at("/charges")).toBeLessThan(at("/periods"));
    expect(at("/periods")).toBeLessThan(at("/consumers"));
    expect(at("/consumers")).toBeLessThan(at("/readings/entry"));
    expect(at("/readings/entry")).toBeLessThan(at("/billing/cycle"));
    expect(at("/billing/cycle")).toBeLessThan(at("/cashiering/counter"));
  });

  it("numbers the guided steps in menu order and finds the next one the caller may open", () => {
    const steps = guidedSteps();
    expect(steps.map((s) => s.number)).toEqual(steps.map((_, i) => i + 1));
    expect(steps[0].path).toBe("/structure");
    expect(nextGuidedStep("/structure", () => true)?.path).toBe("/master-data");
    expect(nextGuidedStep("/rates/new", () => true)?.path).toBe("/charges");
    expect(nextGuidedStep("/rates", (i) => i.path !== "/charges")?.path).toBe("/periods");
    expect(nextGuidedStep("/disconnections", () => true)).toBeUndefined();
    expect(nextGuidedStep("/home", () => true)).toBeUndefined();
  });

  it("finds Charges for each of its tabs", () => {
    expect(findNavItem("/charges/penalties")?.label).toBe("Charges");
  });
});
