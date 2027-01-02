import { describe, expect, it } from "vitest";
import { BLANK_DISCOUNT, BLANK_PENALTY, BLANK_SURCHARGE, normalizeDiscount, normalizeSurcharge } from "../models/charge.model";
import { describeDiscount, describeEarlyPayment, describePenalty, describeSurcharge, fillTemplate, leadText, unknownToken, windowText, PENALTY_TOKENS } from "./charge-summary";

describe("bill text templates", () => {
  it("finds a token the kind of charge doesn't offer", () => {
    expect(unknownToken("{name} on {bill}", PENALTY_TOKENS)).toBeNull();
    expect(unknownToken("{name} {code}", PENALTY_TOKENS)).toBe("code");
    expect(unknownToken(null, PENALTY_TOKENS)).toBeNull();
  });

  it("fills the tokens with example values", () => {
    expect(fillTemplate("{name} on bill {bill} ({basis})", { name: "Late fee", bill: "B-1", basis: "2% unpaid" })).toBe("Late fee on bill B-1 (2% unpaid)");
  });
});

describe("plain-words summaries", () => {
  it("says what a penalty does, with its limits and scope", () => {
    const text = describePenalty({ ...BLANK_PENALTY, value: 10, graceDays: 5, capPercent: 50, minAmount: 20 }, "PHP", "Commercial");
    expect(text).toContain("10% of what is unpaid");
    expect(text).toContain("5 days after its penalty date");
    expect(text).toContain("at least");
    expect(text).toContain("50% of the bill");
    expect(text).toContain("for Commercial consumers");
  });

  it("says whether a discount combines and what it comes off", () => {
    expect(describeDiscount({ ...BLANK_DISCOUNT, appliesTo: "WaterAndSurcharges", canStack: false }, "PHP")).toContain("Given alone");
    expect(describeDiscount(BLANK_DISCOUNT, "PHP")).toContain("Can be combined");
  });

  it("describes a percentage surcharge and a fixed one", () => {
    expect(describeSurcharge({ ...BLANK_SURCHARGE, name: "Sewer", method: "Percent", amount: 10 }, "PHP")).toContain("10% of the water charge");
    expect(describeSurcharge({ ...BLANK_SURCHARGE, name: "Garbage", amount: 25 }, "PHP")).toContain("on every bill");
  });

  it("describes a per-m³ surcharge, one on the water after discounts, and a discount that waives charges", () => {
    expect(describeSurcharge({ ...BLANK_SURCHARGE, name: "Power cost", method: "PerCubicMeter", amount: 0.75 }, "PHP")).toContain("for each m³ used");
    expect(describeSurcharge({ ...BLANK_SURCHARGE, name: "E-VAT", method: "Percent", amount: 12, base: "NetWater" }, "PHP")).toContain("12% of the water charge after discounts");
    expect(describeDiscount({ ...BLANK_DISCOUNT, maxConsumption: 30, consumptionRule: "FirstCubicMetersOnly" }, "PHP")).toContain("only on the first 30 m³");
    expect(describeDiscount({ ...BLANK_DISCOUNT, maxConsumption: 30 }, "PHP")).toContain("for bills up to 30 m³");
    expect(describeDiscount({ ...BLANK_DISCOUNT, waivedSurchargeIds: ["a"] }, "PHP", ["Garbage fee"])).toContain("not charged Garbage fee");
    expect(describeDiscount({ ...BLANK_DISCOUNT, exemptsVat: true }, "PHP")).toContain("E-VAT is not charged");
    expect(describeDiscount(BLANK_DISCOUNT, "PHP")).not.toContain("E-VAT");
  });

  it("names a date window", () => {
    expect(windowText(null, null)).toBe("Always");
    expect(windowText("2027-01-01", null)).toMatch(/^From /);
    expect(windowText(null, "2027-12-31")).toMatch(/^Until /);
  });
});

describe("presets saved before newer fields existed", () => {
  it("get defaults for what they lack, so a form can open on them", () => {
    const old = { ...BLANK_DISCOUNT } as Partial<typeof BLANK_DISCOUNT>;
    delete old.waivedSurchargeIds; delete old.consumptionRule;
    const fromNull = normalizeDiscount({ ...BLANK_DISCOUNT, waivedSurchargeIds: null as unknown as string[] });

    expect(normalizeDiscount(old as typeof BLANK_DISCOUNT)).toMatchObject({ waivedSurchargeIds: [], consumptionRule: "OnlyIfBillAtMost" });
    expect(fromNull.waivedSurchargeIds).toEqual([]);
    expect(normalizeSurcharge({ ...BLANK_SURCHARGE, base: undefined as never }).base).toBe("Water");
  });
});

describe("early payment incentives", () => {
  const rule = { name: "Early", isEnabled: true, timing: "BeforeDueDate" as const, lead: 5, method: "Percent" as const, value: 2, maxAmount: 50, classificationId: null, effectiveFrom: "2027-01-01", effectiveTo: null };
  it("says how early the bill has to be paid", () => {
    expect(leadText(rule)).toBe("5 days or more before due");
    expect(leadText({ timing: "BeforeDueDate", lead: 0 })).toBe("By the due date");
    expect(leadText({ timing: "MonthsAhead", lead: 1 })).toBe("1 month or more ahead");
  });
  it("says what it takes off and where", () => {
    expect(describeEarlyPayment(rule, "PHP")).toMatch(/at least 5 days before its due date takes 2% of its water charge.*at most .*50.*off the consumer's next bill/);
    expect(describeEarlyPayment({ ...rule, timing: "MonthsAhead", lead: 3, maxAmount: null }, "PHP")).toMatch(/at least 3 months before its due date, from money paid in advance/);
  });
});
