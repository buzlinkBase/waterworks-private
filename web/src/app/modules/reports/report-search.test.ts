import { describe, expect, it } from "vitest";
import { narrowedTo, reportSearch, widened } from "./report-search";

describe("the address of a report", () => {
  it("keeps what the report knows, as text, and drops what is empty", () => {
    expect(reportSearch({ zone: 1, periodId: "p", channel: null, status: "", other: "x" })).toEqual({ zone: "1", periodId: "p" });
  });

  it("names what a repair report is narrowed to", () => {
    expect(narrowedTo(reportSearch({ problemType: "Main leak", crew: "Team A", timing: "Late", from: "2027-01-01" }))).toEqual(["Main leak", "Team A", "Late"]);
  });

  it("tells what the report is about from what narrows it", () => {
    const search = { from: "2026-12-01", to: "2026-12-01", channel: "Cash", status: "Posted" };
    expect(narrowedTo(search)).toEqual(["Cash", "Posted"]);
    expect(widened(search)).toEqual({ from: "2026-12-01", to: "2026-12-01" });
    expect(widened({ zoneId: "z", routeId: "r", status: "Active" })).toEqual({ zoneId: "z", routeId: "r" });
    expect(narrowedTo({ sessionId: "s" })).toEqual(["One cash session"]);
    expect(narrowedTo(widened({ ...search, sessionId: "s" }))).toEqual([]);
  });
});
