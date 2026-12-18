import { describe, expect, it } from "vitest";
import { formatDate, formatMoney, formatReading } from "./format";

describe("formatMoney", () => {
  it("writes pesos with separators and two decimals", () => {
    expect(formatMoney(1250.5)).toBe("₱1,250.50");
  });
  it("shows a dash when the amount is hidden or unknown", () => {
    expect(formatMoney(null)).toBe("—");
    expect(formatMoney(undefined)).toBe("—");
  });
  it("follows the company's currency", () => {
    expect(formatMoney(10, "USD")).toContain("10.00");
  });
});

describe("formatDate / formatReading", () => {
  it("writes an API date for people", () => {
    expect(formatDate("2026-11-30")).toBe("Nov 30, 2026");
    expect(formatDate(null)).toBe("—");
  });
  it("drops needless zeros in a reading", () => {
    expect(formatReading(125.5)).toBe("125.5");
    expect(formatReading(100)).toBe("100");
  });
});
