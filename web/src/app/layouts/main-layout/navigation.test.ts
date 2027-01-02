import { describe, expect, it } from "vitest";
import { canSeeNavItem, findNavItem, guidedSteps, nextGuidedStep, SETTINGS_PATH, WATERWORKS_NAV, type NavItem } from "./navigation";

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
  const steps = guidedSteps().map((s) => s.path);

  it("lists each page once", () => {
    expect(new Set(paths).size).toBe(paths.length);
  });

  it("lists the daily work first and Setup at the bottom, without numbers", () => {
    expect(WATERWORKS_NAV.map((g) => g.label)).toEqual(["Start", "Consumers", "Readings", "Billing", "Payments", "Follow-up", "Maintenance", "Reports", "Analytics", "Approvals", "Setup"]);
  });

  it("still guides through setup before consumers, readings before billing, and billing before payments", () => {
    const at = (p: string) => steps.indexOf(p);
    expect(at("/structure")).toBe(0);
    expect(at("/structure")).toBeLessThan(at("/rates"));
    expect(at("/rates")).toBeLessThan(at("/charges"));
    expect(at("/charges")).toBeLessThan(at("/periods"));
    expect(at("/periods")).toBeLessThan(at("/settings"));
    expect(at("/settings")).toBeLessThan(at("/consumers"));
    expect(at("/consumers")).toBeLessThan(at("/readings/entry"));
    expect(at("/readings/entry")).toBeLessThan(at("/billing/cycle"));
    expect(at("/billing/cycle")).toBeLessThan(at("/cashiering/counter"));
  });

  it("numbers the guided steps and finds the next one the caller may open", () => {
    const steps = guidedSteps();
    expect(steps.map((s) => s.number)).toEqual(steps.map((_, i) => i + 1));
    expect(steps[0].path).toBe("/structure");
    expect(nextGuidedStep("/structure", () => true)?.path).toBe("/master-data");
    expect(nextGuidedStep("/rates/new", () => true)?.path).toBe("/charges");
    expect(nextGuidedStep("/rates", (i) => i.path !== "/charges")?.path).toBe("/periods");
    expect(nextGuidedStep("/settings/disputes", () => true)?.path).toBe("/consumers");
    expect(nextGuidedStep("/cashiering/counter", () => true)).toBeUndefined();
    expect(nextGuidedStep("/home", () => true)).toBeUndefined();
  });

  it("keeps the reports out of the side menu, but finds each as a page of its own", () => {
    const reports = WATERWORKS_NAV.find((g) => g.label === "Reports")!.items;
    expect(reports.filter((r) => !r.under).map((r) => r.label)).toEqual(["All reports", "Scheduled reports"]);
    expect(WATERWORKS_NAV.flatMap((g) => g.items).filter((i) => i.under).every((i) => findNavItem(i.under!)?.path === i.under)).toBe(true);
    expect(findNavItem("/reports/consumer-ledger")?.label).toBe("Consumer ledger");
    expect(findNavItem("/reports/ledger")?.label).toBe("Ledger");
  });

  it("finds Charges for each of its tabs", () => {
    expect(findNavItem("/charges/penalties")?.label).toBe("Charges");
    expect(findNavItem("/charges/connection-fees")?.label).toBe("Charges");
    expect(findNavItem(SETTINGS_PATH)?.label).toBe("Settings");
    expect(findNavItem("/settings/disconnection")?.label).toBe("Settings");
    expect(findNavItem("/disconnections/due")?.label).toBe("For disconnection");
    expect(findNavItem("/disconnections")?.label).toBe("Disconnection orders");
  });
});
