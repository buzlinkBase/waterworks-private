import { formatMoney } from "@/shared/utils/format";
import type { AnalyticsKpi, AnalyticsUnit } from "../models/analytics.model";

const NUMBER = new Intl.NumberFormat("en-PH", { maximumFractionDigits: 2 });
const SHORT = new Intl.NumberFormat("en-PH", { maximumFractionDigits: 1 });

/** A figure as it is read: "₱1,250.50", "92.4%", "3 days". Nothing to work it out from reads as a dash. */
export function formatValue(value: number | null | undefined, unit: AnalyticsUnit, currency: string): string {
  if (value === null || value === undefined) return "—";
  if (unit === "Currency") return formatMoney(value, currency);
  if (unit === "Percent") return `${NUMBER.format(value)}%`;
  if (unit === "Days") return `${NUMBER.format(value)} ${value === 1 ? "day" : "days"}`;
  if (unit === "Hours") return `${NUMBER.format(value)} ${value === 1 ? "hour" : "hours"}`;
  if (unit === "Volume") return `${NUMBER.format(value)} m³`;
  return NUMBER.format(value);
}

/** The same for a headline, where centavos of a large amount are only noise. */
export function formatHeadline(value: number | null, unit: AnalyticsUnit, currency: string): string {
  return unit === "Currency" && value !== null && Math.abs(value) >= 1000
    ? new Intl.NumberFormat("en-PH", { style: "currency", currency, maximumFractionDigits: 0 }).format(value)
    : formatValue(value, unit, currency);
}

/** A short axis label: "₱1.2M", "92%". */
export function formatAxis(value: number, unit: AnalyticsUnit, currency: string): string {
  const options: Intl.NumberFormatOptions = { notation: "compact", maximumFractionDigits: 1 };
  if (unit === "Currency") return new Intl.NumberFormat("en-PH", { ...options, style: "currency", currency, minimumFractionDigits: 0 }).format(value);
  return `${new Intl.NumberFormat("en-PH", options).format(value)}${unit === "Percent" ? "%" : unit === "Volume" ? " m³" : ""}`;
}

/** Whether a rise is good news. A figure without one is neither. */
export type KpiDirection = "up-is-good" | "down-is-good";
export interface KpiChange { text: string; trend: "up" | "down" | "flat"; tone: "good" | "bad" | "neutral" }

const signed = (value: number, suffix: string) => `${value > 0 ? "+" : value < 0 ? "−" : ""}${SHORT.format(Math.abs(value))}${suffix}`;

/** The change since the period before: a rate in points, anything else in percent. Null when there is nothing to compare. */
export function kpiChange({ value, previous, unit }: Pick<AnalyticsKpi, "value" | "previous" | "unit">, direction?: KpiDirection): KpiChange | null {
  if (value === null || previous === null) return null;
  const difference = value - previous;
  if (difference === 0) return { text: "No change", trend: "flat", tone: "neutral" };
  const trend = difference > 0 ? "up" : "down";
  const tone = !direction ? "neutral" : (trend === "up") === (direction === "up-is-good") ? "good" : "bad";
  if (unit === "Percent") return { text: signed(difference, " pts"), trend, tone };
  return { text: previous === 0 ? "New" : signed((difference / Math.abs(previous)) * 100, "%"), trend, tone };
}
