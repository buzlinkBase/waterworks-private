export type Frequency = "Daily" | "Weekly" | "Monthly";

export const DAYS = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];

/** 0 to 23 as people say it: "12 am", "7 am", "1 pm". */
export const hourLabel = (hour: number) => `${hour % 12 === 0 ? 12 : hour % 12} ${hour < 12 ? "am" : "pm"}`;

export function whenLabel(s: { frequency: Frequency; dayOfWeek: string | null; dayOfMonth: number | null; hour: number }) {
  const at = hourLabel(s.hour);
  if (s.frequency === "Weekly") return `Every ${s.dayOfWeek}, ${at}`;
  if (s.frequency === "Monthly") return `Day ${s.dayOfMonth} of the month, ${at}`;
  return `Every day, ${at}`;
}
