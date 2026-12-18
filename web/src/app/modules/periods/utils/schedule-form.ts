import { z } from "zod";

const date = (label: string) => z.string({ error: `${label} is required` }).min(1, `${label} is required`);

/** Reading, then the bill, then due, then penalties start, then service may be cut: each date on or after the one before. */
export const scheduleSchema = z.object({
  readerName: z.string().trim().max(200, "At most 200 characters").nullable(),
  readingFrom: date("The first day of reading"),
  readingTo: date("The last day of reading"),
  billDate: date("The bill date"),
  dueDate: date("The due date"),
  penaltyDate: date("The penalty date"),
  disconnectionDate: date("The disconnection date"),
}).superRefine((v, ctx) => {
  const order: [keyof typeof v, keyof typeof v, string][] = [
    ["readingFrom", "readingTo", "Can't be before the first day of reading"],
    ["readingTo", "billDate", "Can't be before the last day of reading"],
    ["billDate", "dueDate", "Can't be before the bill date"],
    ["dueDate", "penaltyDate", "Can't be before the due date"],
    ["penaltyDate", "disconnectionDate", "Can't be before the penalty date"],
  ];
  for (const [before, after, message] of order) {
    const a = v[before]; const b = v[after];
    if (a && b && b < a) ctx.addIssue({ code: "custom", path: [after], message });
  }
});

export type ScheduleFormValues = z.infer<typeof scheduleSchema>;

export const MONTHS = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];

/** The month to offer first: the one after the latest period, or the current month when there is none. */
export function nextPeriod(latest: { year: number; month: number } | undefined, now: Date = new Date()): { year: number; month: number } {
  if (!latest) return { year: now.getFullYear(), month: now.getMonth() + 1 };
  return latest.month === 12 ? { year: latest.year + 1, month: 1 } : { year: latest.year, month: latest.month + 1 };
}
