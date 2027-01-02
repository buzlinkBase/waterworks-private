import { describe, expect, it } from "vitest";
import { amountThrough, coverage, penaltyLeft, previewAllocation } from "./allocation";
import type { OpenItem } from "./models/cashiering.model";

const item = (id: string, open: number): OpenItem => ({ ledgerEntryId: id, date: "2026-12-01", description: id, reference: null, charged: open, open, billId: null, isPenalty: false, earlyDiscount: 0, earlyUntil: null });

describe("previewAllocation", () => {
  const items = [item("old", 100), item("new", 378)];
  it("settles the oldest first", () => {
    const { shares, advance } = previewAllocation(items, 150);
    expect(shares.map((s) => [s.item.ledgerEntryId, s.amount])).toEqual([["old", 100], ["new", 50]]);
    expect(advance).toBe(0);
  });
  it("keeps the excess as advance", () => expect(previewAllocation(items, 500).advance).toBe(22));
  it("handles cents without drift", () => expect(previewAllocation([item("a", 0.1), item("b", 0.2)], 0.3).advance).toBe(0));
  it("takes nothing when nothing is owed", () => expect(previewAllocation([], 50)).toEqual({ shares: [], advance: 50 }));
});

describe("ticking items", () => {
  const items = [item("oldest", 100), item("middle", 378), item("newest", 455.06)];
  it("adds up an item and every older one", () => {
    expect([0, 1, 2, 3].map((n) => amountThrough(items, n))).toEqual([0, 100, 478, 933.06]);
    expect(amountThrough([item("a", 0.1), item("b", 0.2)], 2)).toBe(0.3);
    expect(amountThrough([], 0)).toBe(0);
  });
  it("shows what an amount pays in full, in part or not at all", () => {
    expect(coverage(items, 0)).toEqual(["none", "none", "none"]);
    expect(coverage(items, 50)).toEqual(["part", "none", "none"]);
    expect(coverage(items, 100)).toEqual(["full", "none", "none"]);
    expect(coverage(items, 150)).toEqual(["full", "part", "none"]);
    expect(coverage(items, 1000)).toEqual(["full", "full", "full"]);
    expect(coverage([], 50)).toEqual([]);
  });
  it("ticks exactly the items an amount was made from", () => {
    const cents = [item("a", 0.1), item("b", 0.2), item("c", 0.7)];
    expect(coverage(cents, amountThrough(cents, 2))).toEqual(["full", "full", "none"]);
  });
});

describe("penaltyLeft", () => {
  const march = { billId: "march", earlyDiscount: 78.75, earlyUntil: "2027-03-31" };
  const february = { ...item("february", 455.06), billId: "february" };
  const items = [february, { ...item("march", 1814), ...march }, { ...item("penalty", 22.75), ...march, isPenalty: true }];
  it("tells what stays and what its bill doesn't earn", () => {
    expect(penaltyLeft(items, 2269.06)).toEqual({ amount: 22.75, earlyDiscount: 78.75, earlyUntil: "2027-03-31" });
    expect(penaltyLeft(items, 2279.06)?.amount).toBe(12.75);
  });
  it("says nothing when everything is paid, or more than a penalty is left", () => {
    for (const amount of [0, 455.06, 2269.05, 2291.81, 3000]) expect(penaltyLeft(items, amount)).toBeNull();
  });
  it("counts the discount an older bill earns with this payment", () => {
    const earning = (earlyDiscount: number) => [{ ...february, earlyDiscount, earlyUntil: "2027-02-28" }, items[1], items[2]];
    expect(penaltyLeft(earning(25.04), 2269.06)).toBeNull();
    expect(penaltyLeft(earning(20), 2269.06)?.amount).toBe(2.75);
  });
});
