/** What a report is about, as its address and the API name it. */
export const ASKED = ["periodId", "from", "to", "consumerId", "zoneId", "routeId"] as const;
/** What narrows a detailed report to one figure of the summary it was opened from. */
const WORDS = ["barangay", "zone", "classification", "channel", "cashier", "type", "charge", "status", "problemType", "priority", "crew", "technician", "asset", "cause", "material", "timing", "age"] as const;
const NARROWED = [...WORDS, "sessionId"] as const;

export type ReportSearch = Partial<Record<(typeof ASKED)[number] | (typeof NARROWED)[number], string>>;

/** The known, filled-in parts of an address or of a link from the API. The router reads a zone named 1 as a number, so all become text. */
export function reportSearch(raw: Record<string, unknown>): ReportSearch {
  const found: ReportSearch = {};
  for (const key of [...ASKED, ...NARROWED]) {
    const value = raw[key];
    if (value !== undefined && value !== null && value !== "") found[key] = String(value);
  }
  return found;
}

/** The report without what narrows it. */
export const widened = (search: ReportSearch): ReportSearch => Object.fromEntries(Object.entries(search).filter(([k]) => (ASKED as readonly string[]).includes(k)));

/** What the report is narrowed to, in words. */
export const narrowedTo = (search: ReportSearch): string[] => [...WORDS.flatMap((k) => search[k] ?? []), ...(search.sessionId ? ["One cash session"] : [])];
