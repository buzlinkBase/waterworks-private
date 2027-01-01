import { describe, expect, it } from "vitest";
import { previewAllocation } from "./allocation";
import type { OpenItem } from "./models/cashiering.model";

const item = (id: string, open: number): OpenItem => ({ ledgerEntryId: id, date: "2026-12-01", description: id, reference: null, charged: open, open, billId: null });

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
