import dayjs from "dayjs";
import { describe, expect, it } from "vitest";
import { AREAS, seriesDrill } from "../constants/areas.const";
import { recordPath } from "../components/records-drawer";
import type { AnalyticsRecord, AnalyticsResult } from "../models/analytics.model";
import { analyticsSheets } from "./analytics-export";
import { formatAxis, formatHeadline, formatValue, kpiChange } from "./analytics-format";
import { filterFromSearch, openedFromSearch } from "./analytics-search";

describe("the page's address", () => {
  const today = dayjs("2026-12-31");
  it("falls back to the last 12 months when the range is missing, impossible or backwards", () => {
    const year = { from: "2026-01-01", to: "2026-12-31" };
    for (const search of [{}, { from: "2026-02-30", to: "2026-03-01" }, { from: "2026-03-01", to: "2026-02-01" }, { from: 5, to: null }]) expect(filterFromSearch(search, today)).toEqual(year);
    expect(filterFromSearch({ from: "2026-11-01", to: "2026-11-30", zoneId: "z1", classificationId: " " }, today)).toEqual({ from: "2026-11-01", to: "2026-11-30", zoneId: "z1" });
  });
  it("remembers the opened figure", () => {
    expect(openedFromSearch({})).toBeNull();
    expect(openedFromSearch({ figure: "zone", key: "z1", title: "Zone 1" })).toEqual({ figure: "zone", key: "z1", title: "Zone 1" });
  });
});

describe("the figures", () => {
  it("are written by their unit, and a missing one is a dash, not zero", () => {
    expect(formatValue(1250.5, "Currency", "PHP")).toBe("₱1,250.50");
    expect(formatHeadline(1250.5, "Currency", "PHP")).toBe("₱1,251");
    expect(formatValue(1, "Days", "PHP")).toBe("1 day");
    expect(formatValue(1, "Hours", "PHP")).toBe("1 hour");
    expect(formatValue(1250.5, "Volume", "PHP")).toBe("1,250.5 m³");
    expect(formatValue(null, "Percent", "PHP")).toBe("—");
    expect(formatValue(0, "Percent", "PHP")).toBe("0%");
    expect(formatAxis(1_200_000, "Currency", "PHP")).toBe("₱1.2M");
  });
  it("say how they changed, and whether that is good", () => {
    expect(kpiChange({ value: 90, previous: 80, unit: "Percent" }, "up-is-good")).toEqual({ text: "+10 pts", trend: "up", tone: "good" });
    expect(kpiChange({ value: 3, previous: 2, unit: "Count" }, "down-is-good")).toEqual({ text: "+50%", trend: "up", tone: "bad" });
    expect(kpiChange({ value: 50, previous: 100, unit: "Currency" })).toEqual({ text: "−50%", trend: "down", tone: "neutral" });
    expect(kpiChange({ value: 5, previous: 0, unit: "Count" })?.text).toBe("New");
    expect(kpiChange({ value: 5, previous: null, unit: "Count" })).toBeNull();
  });
});

describe("opening a figure", () => {
  it("opens a channel's own part, and nothing for a comparison with last year", () => {
    expect(seriesDrill(AREAS.collections, "channel:c-1")).toEqual({ figure: "channel", key: "c-1" });
    expect(seriesDrill(AREAS.billing, "average")).toEqual({ figure: "bills" });
    expect(seriesDrill(AREAS.billing, "lastYear")).toBeNull();
  });
  it("opens the consumer, or the list of a record without one, where the person may go", () => {
    const record = (r: Partial<AnalyticsRecord>) => ({ kind: "bill", id: "1", consumerId: "c1", ...r }) as AnalyticsRecord;
    expect(recordPath(record({}), () => true)).toBe("/consumers/c1");
    expect(recordPath(record({}), () => false)).toBeNull();
    expect(recordPath(record({ kind: "application", consumerId: null }), () => true)).toBe("/applications");
    expect(recordPath(record({ consumerId: null }), () => true)).toBeNull();
  });
  it("opens a job order or a service request itself, also when it is about a consumer", () => {
    const record = (kind: string) => ({ kind, id: "1", consumerId: "c1" }) as AnalyticsRecord;
    expect(recordPath(record("job"), () => true)).toBe("/job-orders/1");
    expect(recordPath(record("approval-joborder"), () => true)).toBe("/job-orders/1");
    expect(recordPath(record("request"), () => true)).toBe("/service-requests?request=1");
    expect(recordPath(record("job"), (p) => p === "waterworks:Consumer:View")).toBeNull();
  });
});

it("exports numbers, with sheet names Excel accepts", () => {
  const result: AnalyticsResult = {
    from: "2026-11-01", to: "2026-12-31", kpis: [{ key: "low", label: "Running low", value: 3, previous: null, unit: "Count", isNow: true }],
    seriesDefinitions: [{ key: "a", label: "A", unit: "Count" }], series: [{ period: "2026-11", values: {} }],
    breakdowns: [{ key: "slow", title: "Slow-moving now: none left in 90 days (top 100)", columns: [{ key: "v", label: "V", unit: "Volume" }], rows: [{ key: "1", label: "Pen", values: { v: 2 } }] }],
  };
  const sheets = analyticsSheets(result);
  expect(sheets[0].rows[2]).toEqual(["Running low (today)", 3, null, "Count"]);
  expect(sheets[1].rows[1]).toEqual(["Nov 2026", null]);
  expect(sheets[2].rows[0]).toEqual(["Name", "V (m³)"]);
  expect(sheets[2].rows[1]).toEqual(["Pen", 2]);
  expect(sheets.every((s) => s.name.length <= 31 && !/[[\]:*?/\\]/.test(s.name))).toBe(true);
});
