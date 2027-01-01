import dayjs, { type Dayjs } from "dayjs";
import type { AnalyticsDrill, AnalyticsFilter } from "../models/analytics.model";

export const DATE = "YYYY-MM-DD";

/** An opened figure, with the title its list carries. */
export interface OpenedFigure extends AnalyticsDrill { title: string }

const text = (value: unknown) => (typeof value === "string" || typeof value === "number" ? String(value).trim() || undefined : undefined);

/** A real date: an impossible one such as 2026-02-30 doesn't survive the round trip. */
const isDate = (value: unknown): value is string => typeof value === "string" && /^\d{4}-\d{2}-\d{2}$/.test(value) && dayjs(value).format(DATE) === value;

/** The filter in the page's address. A missing or broken range becomes the last 12 months, through today. */
export function filterFromSearch(search: Record<string, unknown>, today: Dayjs = dayjs()): AnalyticsFilter {
  const range = isDate(search.from) && isDate(search.to) && search.from <= search.to
    ? { from: search.from, to: search.to }
    : { from: today.subtract(11, "month").startOf("month").format(DATE), to: today.format(DATE) };
  const zoneId = text(search.zoneId);
  const classificationId = text(search.classificationId);
  return { ...range, ...(zoneId && { zoneId }), ...(classificationId && { classificationId }) };
}

/** The figure the address has open, so Back from a document returns to its list. */
export function openedFromSearch(search: Record<string, unknown>): OpenedFigure | null {
  const figure = text(search.figure);
  if (!figure) return null;
  const key = text(search.key);
  const month = text(search.month);
  return { figure, title: text(search.title) ?? "Details", ...(key && { key }), ...(month && { month }) };
}

/** "2026-12" as "Dec 2026". */
export const formatPeriod = (period: string) => dayjs(`${period}-01`).format("MMM YYYY");
