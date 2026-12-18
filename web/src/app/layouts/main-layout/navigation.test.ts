import { describe, expect, it } from "vitest";
import { canSeeNavItem, findNavItem, WATERWORKS_NAV, type NavItem } from "./navigation";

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
    expect(findNavItem("/home")?.label).toBe("Home");
    expect(findNavItem("/home/anything")?.label).toBe("Home");
    expect(findNavItem("/elsewhere")).toBeUndefined();
  });

  it("uses permission codes of the Water Works product only", () => {
    const codes = WATERWORKS_NAV.flatMap((g) => g.items).flatMap((i) => i.permission ?? []);
    expect(codes.every((c) => c.startsWith("waterworks:"))).toBe(true);
  });
});
