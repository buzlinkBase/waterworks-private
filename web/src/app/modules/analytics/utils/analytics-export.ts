import type { AnalyticsColumn, AnalyticsResult, AnalyticsUnit } from "../models/analytics.model";
import { formatPeriod } from "./analytics-search";

/** The cells are bare numbers, so a heading says what they are in when its label does not. */
const UNIT: Record<AnalyticsUnit, string> = { Volume: "m³", Percent: "%", Count: "", Days: "", Currency: "", Hours: "" };
const heading = (c: AnalyticsColumn) => (UNIT[c.unit] ? `${c.label} (${UNIT[c.unit]})` : c.label);

export interface Sheet { name: string; rows: (string | number | null)[][] }

/** Excel takes at most 31 characters, and none of these. */
const sheetName = (title: string) => title.replace(/[[\]:*?/\\]/g, " ").slice(0, 31).trim();

/** A page as sheets: the headline figures, the months, and one per breakdown. Figures stay numbers, so they can be summed. */
export function analyticsSheets(result: AnalyticsResult): Sheet[] {
  return [
    {
      name: "Summary",
      rows: [["Figure", "Value", "Period before", "Unit"], ["Period", `${result.from} to ${result.to}`, null, null], ...result.kpis.map((k) => [k.isNow ? `${k.label} (today)` : k.label, k.value, k.previous, UNIT[k.unit] || k.unit])],
    },
    {
      name: "By month",
      rows: [["Month", ...result.seriesDefinitions.map(heading)], ...result.series.map((p) => [formatPeriod(p.period), ...result.seriesDefinitions.map((s) => p.values[s.key] ?? null)])],
    },
    ...result.breakdowns.map((b) => ({
      name: sheetName(b.title),
      rows: [["Name", ...b.columns.map(heading)], ...b.rows.map((r) => [r.label, ...b.columns.map((c) => r.values[c.key] ?? null)])],
    })),
  ];
}

export async function downloadAnalytics(result: AnalyticsResult, title: string): Promise<void> {
  const XLSX = await import("xlsx");
  const book = XLSX.utils.book_new();
  for (const sheet of analyticsSheets(result)) XLSX.utils.book_append_sheet(book, XLSX.utils.aoa_to_sheet(sheet.rows), sheet.name);
  XLSX.writeFile(book, `${title} ${result.from} to ${result.to}.xlsx`);
}
