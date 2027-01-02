import dayjs from "dayjs";

/** An amount in the company's currency (set in Admin), e.g. "₱1,250.50". Negative reads as "-₱20.00". */
export function formatMoney(amount: number | null | undefined, currency = "PHP"): string {
  if (amount === null || amount === undefined) return "—";
  return new Intl.NumberFormat("en-PH", { style: "currency", currency }).format(amount);
}

/** A date the API sends as "YYYY-MM-DD", written for people: "Nov 30, 2026". */
export function formatDate(value: string | null | undefined): string {
  return value ? dayjs(value).format("MMM D, YYYY") : "—";
}

/** A reading in cubic metres, without needless zeros: 125.5, 100. */
export function formatReading(value: number | null | undefined): string {
  return value === null || value === undefined ? "—" : new Intl.NumberFormat("en-PH", { maximumFractionDigits: 3 }).format(value);
}

/** A moment, in the reader's own time: "Nov 30, 2026 2:05 PM". */
export function formatDateTime(value: string | null | undefined): string {
  return value ? dayjs(value).format("MMM D, YYYY h:mm A") : "—";
}
