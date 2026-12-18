import { describe, expect, it } from "vitest";
import { nextPeriod, scheduleSchema, type ScheduleFormValues } from "./schedule-form";

const ok: ScheduleFormValues = {
  readerName: "Juan", readingFrom: "2026-12-01", readingTo: "2026-12-05", billDate: "2026-12-08",
  dueDate: "2026-12-20", penaltyDate: "2026-12-25", disconnectionDate: "2026-12-28",
};
const problems = (v: ScheduleFormValues) => { const r = scheduleSchema.safeParse(v); return r.success ? [] : r.error.issues.map((i) => `${String(i.path[0])}: ${i.message}`); };

describe("the schedule form", () => {
  it("accepts dates in the order of the billing cycle, and equal dates", () => {
    expect(problems(ok)).toEqual([]);
    expect(problems({ ...ok, billDate: ok.readingTo, dueDate: ok.readingTo })).toEqual([]);
  });

  it("names the date that is out of order", () => {
    expect(problems({ ...ok, readingTo: "2026-11-30" })).toContain("readingTo: Can't be before the first day of reading");
    expect(problems({ ...ok, dueDate: "2026-12-07" })).toContain("dueDate: Can't be before the bill date");
    expect(problems({ ...ok, disconnectionDate: "2026-12-24" })).toContain("disconnectionDate: Can't be before the penalty date");
  });

  it("needs every date", () => {
    expect(problems({ ...ok, billDate: "" })).toContain("billDate: The bill date is required");
  });
});

describe("nextPeriod", () => {
  it("is the month after the latest period, rolling over the year", () => {
    expect(nextPeriod({ year: 2026, month: 11 })).toEqual({ year: 2026, month: 12 });
    expect(nextPeriod({ year: 2026, month: 12 })).toEqual({ year: 2027, month: 1 });
  });
  it("is the current month when there are no periods yet", () => {
    expect(nextPeriod(undefined, new Date(2026, 11, 18))).toEqual({ year: 2026, month: 12 });
  });
});
