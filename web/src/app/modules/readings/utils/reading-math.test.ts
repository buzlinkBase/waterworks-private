import { describe, expect, it } from "vitest";
import { consumptionOf, liveFlags, parseReading } from "./reading-math";

describe("parseReading", () => {
  it("reads whole numbers, decimals and thousands separators", () => {
    expect(parseReading("125")).toEqual({ value: 125, valid: true });
    expect(parseReading("1,250.5")).toEqual({ value: 1250.5, valid: true });
    expect(parseReading(" 7.125 ")).toEqual({ value: 7.125, valid: true });
  });
  it("treats blank as nothing entered, and rejects what is not a reading", () => {
    expect(parseReading("  ")).toEqual({ value: null, valid: true });
    for (const bad of ["abc", "-5", "1.2345", "12.", "1e3"]) expect(parseReading(bad).valid).toBe(false);
  });
});

describe("consumptionOf", () => {
  it("is current minus previous, without float noise", () => {
    expect(consumptionOf(100, 112.5)).toBe(12.5);
    expect(consumptionOf(0.1, 0.3)).toBe(0.2);
  });
  it("is none when the meter reads lower than before, or a side is missing", () => {
    expect(consumptionOf(100, 90)).toBeNull();
    expect(consumptionOf(null, 5)).toBeNull();
    expect(consumptionOf(5, null)).toBeNull();
  });
});

describe("liveFlags (the same rules as the server)", () => {
  it("flags a reading below the previous one, and nothing else with it", () => {
    expect(liveFlags(100, 90, 10)).toEqual(["BelowPrevious"]);
  });
  it("flags no use", () => {
    expect(liveFlags(100, 100, 10)).toEqual(["Zero"]);
  });
  it("flags use far above the average, but not a small jump or a consumer without history", () => {
    expect(liveFlags(100, 125, 10)).toEqual(["HighConsumption"]); // 25 > 2 × 10 and ≥ 10
    expect(liveFlags(100, 108, 2)).toEqual([]);                   // 8 is under the 10 m³ minimum
    expect(liveFlags(100, 125, null)).toEqual([]);
    expect(liveFlags(100, 115, 10)).toEqual([]);                  // 15 is not above 2 × 10
  });
  it("says nothing before there is something to compare", () => {
    expect(liveFlags(null, 5, 5)).toEqual([]);
    expect(liveFlags(5, null, 5)).toEqual([]);
  });
});
