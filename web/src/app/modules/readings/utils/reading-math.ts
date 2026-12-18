import type { ReadingFlag } from "../models/reading.model";

/** The location's defaults (the server reads the real settings; this only gives instant feedback while typing). */
export const HIGH_FACTOR = 2;
export const HIGH_MIN_VOLUME = 10;

/** A typed reading as a number: blank is "nothing entered", anything else that is not a number is invalid. */
export function parseReading(text: string): { value: number | null; valid: boolean } {
  const clean = text.trim().replace(/,/g, "");
  if (clean === "") return { value: null, valid: true };
  if (!/^\d+(\.\d{1,3})?$/.test(clean)) return { value: null, valid: false };
  return { value: Number(clean), valid: true };
}

/** Current minus previous; none when the meter reads lower than before. */
export function consumptionOf(previous: number | null, current: number | null): number | null {
  if (previous === null || current === null || current < previous) return null;
  return Math.round((current - previous) * 1000) / 1000;
}

/** The warnings the server will raise for this reading, so the reader sees them before pressing Enter. */
export function liveFlags(previous: number | null, current: number | null, average: number | null): ReadingFlag[] {
  if (previous === null || current === null) return [];
  if (current < previous) return ["BelowPrevious"];
  const use = current - previous;
  const flags: ReadingFlag[] = [];
  if (use === 0) flags.push("Zero");
  if (average !== null && average > 0 && use >= HIGH_MIN_VOLUME && use > average * HIGH_FACTOR) flags.push("HighConsumption");
  return flags;
}

export const FLAG_LABEL: Record<ReadingFlag, string> = {
  BelowPrevious: "Below previous",
  Zero: "No use",
  HighConsumption: "High use",
};

export const FLAG_COLOR: Record<ReadingFlag, string> = {
  BelowPrevious: "red",
  Zero: "orange",
  HighConsumption: "volcano",
};

export const UNREAD_REASONS = ["No access", "Meter blocked", "Meter damaged", "Meter not found", "Other"];
