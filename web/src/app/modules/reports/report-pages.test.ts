import { describe, expect, it } from "vitest";
import { findReport, NOT_SCHEDULED, REPORT_SECTIONS, searchReports } from "./report-pages.const";
import { hourLabel, whenLabel } from "./schedule-words";

describe("the reports", () => {
  it("are each listed once, and none takes the address of the scheduled reports page", () => {
    const keys = REPORT_SECTIONS.flatMap((s) => s.reports).map((r) => r.key);
    expect(new Set(keys).size).toBe(keys.length);
    expect(keys).not.toContain("scheduled");
    expect(NOT_SCHEDULED.every((k) => findReport(k))).toBe(true);
  });
});

describe("the search for a report", () => {
  const found = (query: string) => searchReports(query, (key) => (key === "leaks" ? "Cubic meters lost" : undefined)).flatMap((s) => s.reports).map((r) => r.key);

  it("looks at the name, the section and the description, in any order of words", () => {
    expect(found("used MATERIALS")).toEqual(["materials-used"]);
    expect(found("receivables summary")).toEqual(["receivable-summary"]);
    expect(found("cubic")).toEqual(["leaks"]);
    expect(found("nothing like it")).toEqual([]);
  });
});

describe("when a scheduled report is sent", () => {
  it("reads like a sentence", () => {
    expect([0, 7, 12, 13, 23].map(hourLabel)).toEqual(["12 am", "7 am", "12 pm", "1 pm", "11 pm"]);
    expect(whenLabel({ frequency: "Daily", dayOfWeek: null, dayOfMonth: null, hour: 7 })).toBe("Every day, 7 am");
    expect(whenLabel({ frequency: "Weekly", dayOfWeek: "Monday", dayOfMonth: null, hour: 7 })).toBe("Every Monday, 7 am");
    expect(whenLabel({ frequency: "Monthly", dayOfWeek: null, dayOfMonth: 5, hour: 7 })).toBe("Day 5 of the month, 7 am");
  });
});
