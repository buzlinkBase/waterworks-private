import { describe, expect, it } from "vitest";
import { canSeeNavItem, WATERWORKS_NAV } from "@/app/layouts/main-layout/navigation";
import { landingPath } from "./landing";

const visibleTo = (...held: string[]) =>
  WATERWORKS_NAV.flatMap((g) => g.items).filter((i) => canSeeNavItem(i, (...codes) => codes.some((c) => held.includes(c)))).map((i) => i.path);
const everything = WATERWORKS_NAV.flatMap((g) => g.items).map((i) => i.path);
const reader = visibleTo("waterworks:Consumer:View", "waterworks:Meter:View", "waterworks:Reading:View", "waterworks:Reading:Capture");
const cashier = visibleTo("waterworks:Cashiering:Receive", "waterworks:Cashiering:View", "waterworks:Water Reports:View", "waterworks:Consumer:View");

const technician = visibleTo("waterworks:Consumer:View", "waterworks:Service Request:View", "waterworks:Job Order:View", "waterworks:Job Order:Execute");

describe("landingPath", () => {
  it("takes a technician to their jobs", () => {
    expect(landingPath(technician, { migrating: false, cashier: false })).toBe("/my-jobs");
  });

  it("takes whoever works on the migration to it, until it is declared complete", () => {
    expect(landingPath(everything, { migrating: true, cashier: false })).toBe("/migration");
    expect(landingPath(everything, { migrating: false, cashier: false })).toBe("/dashboard");
  });

  it("takes a cashier to the counter and a meter reader to the readings, migration or not", () => {
    for (const migrating of [true, false]) {
      expect(landingPath(cashier, { migrating, cashier: true })).toBe("/cashiering/counter");
      expect(landingPath(reader, { migrating, cashier: false })).toBe("/readings/entry");
    }
  });

  it("falls back to the first page a person may open, and says so when there is none", () => {
    expect(landingPath(visibleTo("waterworks:Consumer:View"), { migrating: true, cashier: false })).toBe("/consumers");
    expect(landingPath(visibleTo(), { migrating: true, cashier: false })).toBeUndefined();
  });

  it("never sends anyone back to the landing address", () => {
    expect(everything).not.toContain("/home");
  });
});
