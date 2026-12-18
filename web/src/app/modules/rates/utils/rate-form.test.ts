import { describe, expect, it } from "vitest";
import type { RateSetDetail } from "../models/rate.model";
import { BLANK_LIST, rateSetSchema, toFormValues, toRequest, type RateFormValues } from "./rate-form";

const base = (extra: Partial<RateFormValues> = {}): RateFormValues => ({
  name: "2026", method: "WholeUsageBracket", scope: "Location", scopeId: null, effectiveFrom: "2026-01-01", effectiveTo: null, isActive: true,
  lists: [{ classificationId: "res", meterSize: null, tiers: [{ upTo: 10, rate: 0, fixedAmount: 150 }, { upTo: null, rate: 18, fixedAmount: 0 }] }],
  ...extra,
});

const messages = (values: RateFormValues) => {
  const result = rateSetSchema.safeParse(values);
  return result.success ? [] : result.error.issues.map((i) => i.message);
};

describe("the rate set form", () => {
  it("accepts a complete price list", () => {
    expect(messages(base())).toEqual([]);
  });

  it("needs a target when the scope is not the whole location", () => {
    expect(messages(base({ scope: "Zone", scopeId: null }))).toContain("Choose which one");
    expect(messages(base({ scope: "Zone", scopeId: "z1" }))).toEqual([]);
  });

  it("needs the last day to be after the first", () => {
    expect(messages(base({ effectiveTo: "2025-12-31" }))).toContain("Can't be before the first day");
  });

  it("needs each tier to end above the one before, and only the last may be open", () => {
    const list = base().lists[0];
    expect(messages(base({ lists: [{ ...list, tiers: [{ upTo: 20, rate: 0, fixedAmount: 0 }, { upTo: 10, rate: 1, fixedAmount: 0 }, { upTo: null, rate: 2, fixedAmount: 0 }] }] })))
      .toContain("Must be above the tier before");
    expect(messages(base({ lists: [{ ...list, tiers: [{ upTo: null, rate: 0, fixedAmount: 0 }, { upTo: null, rate: 1, fixedAmount: 0 }] }] })))
      .toContain("Enter where this tier ends");
  });

  it("limits the decimals of a rate and a fixed charge", () => {
    const list = base().lists[0];
    expect(messages(base({ lists: [{ ...list, tiers: [{ upTo: null, rate: 1.00001, fixedAmount: 0 }] }] }))).toContain("At most 4 decimals");
    expect(messages(base({ lists: [{ ...list, tiers: [{ upTo: null, rate: 1, fixedAmount: 0.005 }] }] }))).toContain("At most 2 decimals");
  });
});

describe("the request", () => {
  it("makes the last tier of every list open-ended, whatever the row held", () => {
    const values = base({ lists: [{ classificationId: "res", meterSize: " 1/2 ", tiers: [{ upTo: 10, rate: 0, fixedAmount: 150 }, { upTo: 99, rate: 18, fixedAmount: 0 }] }] });
    const request = toRequest(values);
    expect(request.tiers.map((t) => t.upTo)).toEqual([10, null]);
    expect(request.tiers[0].meterSize).toBe("1/2");
  });

  it("sends no target for the whole location", () => {
    expect(toRequest(base({ scopeId: "left over" })).scopeId).toBeNull();
  });
});

describe("reading a saved rate set back into the form", () => {
  it("groups tiers of the same classification and size into one price list", () => {
    const detail: RateSetDetail = {
      id: "1", name: "2026", method: "Progressive", scope: "Location", scopeId: null, scopeName: "Whole location",
      effectiveFrom: "2026-01-01", effectiveTo: null, isActive: true, isLocked: false,
      tiers: [
        { classificationId: "res", classificationName: "Residential", meterSize: null, upTo: 10, rate: 0, fixedAmount: 150 },
        { classificationId: "res", classificationName: "Residential", meterSize: null, upTo: null, rate: 18, fixedAmount: 0 },
        { classificationId: "com", classificationName: "Commercial", meterSize: "1/2", upTo: null, rate: 30, fixedAmount: 0 },
      ],
    };
    const values = toFormValues(detail);
    expect(values.lists).toHaveLength(2);
    expect(values.lists[0].tiers).toHaveLength(2);
    expect(values.lists[1].meterSize).toBe("1/2");
  });

  it("starts a new list with a first tier and an open last tier", () => {
    const list = BLANK_LIST("res");
    expect(list.tiers.map((t) => t.upTo)).toEqual([10, null]);
  });
});
