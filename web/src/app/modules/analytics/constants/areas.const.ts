import { JOB_VIEW, REQUEST_VIEW } from "@/app/modules/maintenance/constants/permission.const";
import type { AnalyticsArea } from "../models/analytics.model";
import type { KpiDirection } from "../utils/analytics-format";

export const REPORTS_VIEW = "waterworks:Water Reports:View";
export const REPORTS_EXPORT = "waterworks:Water Reports:Export";

/** line: a trend. bar: side by side. stacked: parts of a total. */
export type ChartKind = "line" | "bar" | "stacked";

export interface ChartConfig {
  title: string;
  kind: ChartKind;
  /** Series keys in color order, all of one unit. "channel:*" takes every series that starts so. One the API left out is not drawn. */
  series: string[];
}

export interface AreaConfig {
  title: string;
  subtitle: string;
  /** How the figures are counted. */
  note: string;
  charts: ChartConfig[];
  directions: Record<string, KpiDirection>;
  /** What clicking a headline or a month of a series opens, by key. One that isn't here opens nothing. */
  opens: Record<string, string>;
  /** The columns drawn as bars, per breakdown, all of one unit. Otherwise the first column. */
  bars?: Record<string, string[]>;
  /** The zone and classification filters. */
  hasFilters: boolean;
  /** The page compares the classifications, so choosing one is left out. */
  comparesClassifications?: boolean;
  /** The breakdowns are the point of the page: they come above the charts. */
  breakdownsFirst?: boolean;
}

const same = (...keys: string[]) => Object.fromEntries(keys.map((k) => [k, k]));

export const AREAS: Record<AnalyticsArea, AreaConfig> = {
  billing: {
    title: "Billing analytics", subtitle: "What the bills charged, who was charged, and how much of it is still owed.",
    note: "Posted and released bills by bill date. Drafts are not counted. The price per m³ is the water charge of metered bills before discounts.",
    charts: [
      { title: "What the bills charged", kind: "stacked", series: ["water", "surcharges", "penalties", "installments"] },
      { title: "Paid and unpaid, by month billed", kind: "stacked", series: ["settled", "unpaid"] },
      { title: "Billed, against the same month a year before", kind: "bar", series: ["billed", "lastYear"] },
      { title: "Billed by classification", kind: "stacked", series: ["classification:*"] },
      { title: "Average bill", kind: "line", series: ["average"] },
      { title: "Average price per m³", kind: "line", series: ["price"] },
      { title: "Bills issued", kind: "stacked", series: ["metered", "flat"] },
    ],
    directions: { unpaid: "down-is-good" },
    opens: { ...same("billed", "bills", "unpaid", "settled", "water", "surcharges", "penalties", "installments", "metered", "flat"), average: "bills", price: "metered" },
    hasFilters: true,
  },
  collections: {
    title: "Collection analytics", subtitle: "What was paid, how it was paid, and how soon.",
    note: "Payments by payment date, without reversed ones. Paid on time counts bills by due date: a bill is paid once payments and credits cover it and everything older. Days to pay leaves out bills still open.",
    charts: [
      { title: "Billed and collected", kind: "bar", series: ["billed", "collected"] },
      { title: "Collected ÷ billed", kind: "line", series: ["efficiency"] },
      { title: "Collected by channel", kind: "stacked", series: ["channel:*"] },
      { title: "Bills paid on time, and late or unpaid", kind: "stacked", series: ["onTime", "late"] },
      { title: "Share of bills paid on time", kind: "line", series: ["rate"] },
      { title: "Average days from bill to full payment", kind: "line", series: ["days"] },
      { title: "Payments received", kind: "bar", series: ["payments"] },
      { title: "Reversed payments", kind: "bar", series: ["reversed"] },
    ],
    directions: { collected: "up-is-good", efficiency: "up-is-good", rate: "up-is-good", days: "down-is-good", reversed: "down-is-good" },
    opens: { ...same("collected", "payments", "reversed", "onTime", "late", "rate", "days"), payers: "payments", average: "payments", efficiency: "collected" },
    bars: { zone: ["collected", "billed"], classification: ["collected", "billed"], session: ["short", "over"] },
    hasFilters: true,
  },
  receivables: {
    title: "Receivables analytics", subtitle: "Who owes, how much, and for how long.",
    note: "The figures and breakdowns show today, as on the Aging page. The dates only choose the months of the charts, which show what was owed at the end of each.",
    charts: [
      { title: "Owed at month end", kind: "line", series: ["owedThen"] },
      { title: "Consumers who owed at month end", kind: "line", series: ["owingThen"] },
      { title: "Held in advance at month end", kind: "line", series: ["advanceThen"] },
    ],
    directions: {},
    opens: { ...same("owed", "overdue", "oldest", "advance", "owedThen", "advanceThen"), owing: "owed", average: "owed", owingThen: "owedThen" },
    bars: { state: ["owed", "overdue"], zone: ["owed", "overdue"], route: ["owed", "overdue"], classification: ["owed", "overdue"] },
    hasFilters: true,
  },
  water: {
    title: "Water and reading analytics", subtitle: "How much water is billed, and how the readings go.",
    note: "Water is on posted and released metered bills, by bill date. Readings count for their billing month, always whole months. A rejected reading is not counted until it is read again.",
    charts: [
      { title: "Water billed", kind: "bar", series: ["use"] },
      { title: "Water billed by classification", kind: "stacked", series: ["classification:*"] },
      { title: "Average use per bill", kind: "line", series: ["average"] },
      { title: "Meters read and not read", kind: "stacked", series: ["read", "unread"] },
      { title: "Share of meters read", kind: "line", series: ["rate"] },
      { title: "Readings that needed a second look", kind: "stacked", series: ["high", "zero", "below"] },
    ],
    directions: { rate: "up-is-good", unread: "down-is-good" },
    opens: { ...same("use", "none", "rate", "read", "unread", "high", "zero", "below"), average: "use" },
    bars: { reader: ["read", "unread"] },
    hasFilters: true,
  },
  service: {
    title: "Service analytics", subtitle: "New connections, and service cut and restored.",
    note: "Applications count on the day they were received, connections and cuts on the day they were done. Consumers already disconnected when you moved to Water Works are not counted as cut.",
    charts: [
      { title: "Applications and new connections", kind: "bar", series: ["applied", "connected"] },
      { title: "Average days to connect", kind: "line", series: ["days"] },
      { title: "Disconnected and reconnected", kind: "bar", series: ["cut", "back"] },
      { title: "Applications turned down", kind: "bar", series: ["refused"] },
      { title: "New connection fees by month", kind: "bar", series: ["fees"] },
    ],
    directions: { connected: "up-is-good", days: "down-is-good", cut: "down-is-good", off: "down-is-good" },
    opens: same("active", "applied", "connected", "days", "cut", "back", "off", "refused", "fees"),
    bars: { zone: ["active", "off"], classification: ["active", "off"] },
    hasFilters: true,
  },
  maintenance: {
    title: "Repair analytics", subtitle: "What breaks, how soon it is fixed, and what it costs.",
    note: "Problems count on the day they were reported. Time, cost and being on time count on the day the work was finished. Water lost is the crew's estimate.",
    charts: [
      { title: "Reported, taken on and finished", kind: "bar", series: ["requests", "jobs", "finished"] },
      { title: "Share finished on time", kind: "line", series: ["ontime"] },
      { title: "Average hours from report to repair", kind: "line", series: ["hours"] },
      { title: "Cost of the work", kind: "bar", series: ["cost"] },
      { title: "Water lost, estimated", kind: "bar", series: ["lost"] },
      { title: "Work sent back", kind: "bar", series: ["rework"] },
    ],
    directions: { ontime: "up-is-good", hours: "down-is-good", lost: "down-is-good", requests: "down-is-good" },
    opens: same("requests", "jobs", "finished", "ontime", "hours", "cost", "lost", "open", "late", "rework"),
    bars: { state: ["jobs", "late"] },
    hasFilters: true,
  },
  corrections: {
    title: "Discount and correction analytics", subtitle: "What was taken off the bills, and what was put right after them.",
    note: "Discounts by bill date. Memos count in the month they were approved, not the month of the bill they correct. Disputes count when they were raised.",
    charts: [
      { title: "Discounts by month", kind: "stacked", series: ["type:*"] },
      { title: "Credit and debit memos", kind: "bar", series: ["credit", "debit"] },
      { title: "Disputes raised and closed", kind: "bar", series: ["raised", "closed"] },
    ],
    directions: { raised: "down-is-good", days: "down-is-good" },
    opens: same("discounts", "discounted", "credit", "debit", "raised", "closed", "days", "open"),
    bars: { category: ["credit", "debit"], asker: ["credit", "debit"], zone: ["discounts", "credit", "debit"] },
    hasFilters: true,
  },
  approvals: {
    title: "Approval analytics", subtitle: "What is asked for, how it is decided, and how long it takes.",
    note: "Memos, discounts, new connections, disconnections, transfers and job orders, by the day they were asked for.",
    charts: [
      { title: "Requests, by outcome", kind: "stacked", series: ["approved", "declined", "waiting", "cancelled"] },
      { title: "Average days to decide", kind: "line", series: ["days"] },
    ],
    directions: { rate: "up-is-good", days: "down-is-good" },
    opens: same("sent", "rate", "days", "declined", "pending", "approved", "waiting", "cancelled"),
    bars: { kind: ["approved", "declined", "waiting"], approver: ["approved", "declined"] },
    hasFilters: false,
  },
  classifications: {
    title: "Classification analytics", subtitle: "How many of your consumers each classification is, and its part of the water, the billing and the debts.",
    note: "Consumers are active and disconnected connections, today. Applicants and closed accounts are not counted. Water and billing are on posted and released bills by bill date; water leaves out flat-rate bills. What is owed is today's, closed accounts included.",
    charts: [
      { title: "Bills by classification", kind: "stacked", series: ["bills:*"] },
      { title: "Average use per bill", kind: "line", series: ["averageUse:*"] },
      { title: "Average bill", kind: "line", series: ["averageBill:*"] },
    ],
    directions: {},
    opens: same("consumers", "largest", "use", "billed", "owed"),
    bars: { share: ["consumers", "use", "billed", "owed"] },
    hasFilters: true,
    comparesClassifications: true,
    breakdownsFirst: true,
  },
};

/** What opens a series: its own figure, or the part it stands for. */
export function seriesDrill(config: AreaConfig, series: string): { figure: string; key?: string } | null {
  const colon = series.indexOf(":");
  if (colon > 0) return { figure: series.slice(0, colon), key: series.slice(colon + 1) };
  return config.opens[series] ? { figure: config.opens[series] } : null;
}

/** What a record is called, and where it opens when it is about no consumer. One with a page of its own always opens that. */
export const RECORD_KIND: Record<string, { label: string; path?: string; permission?: string; page?: (id: string) => string }> = {
  bill: { label: "Bill" },
  payment: { label: "Payment" },
  consumer: { label: "Consumer" },
  reading: { label: "Reading" },
  memo: { label: "Memo" },
  dispute: { label: "Bill dispute" },
  discount: { label: "Discount" },
  disconnection: { label: "Disconnection order" },
  meter: { label: "Meter", path: "/meters", permission: "waterworks:Meter:View" },
  application: { label: "New connection", path: "/applications", permission: "waterworks:Service Application:View" },
  "cash-session": { label: "Cash session", path: "/cashiering/sessions", permission: "waterworks:Cashiering:View" },
  job: { label: "Job order", page: (id) => `/job-orders/${id}`, permission: JOB_VIEW },
  request: { label: "Service request", page: (id) => `/service-requests?request=${id}`, permission: REQUEST_VIEW },
  "approval-joborder": { label: "Job order", page: (id) => `/job-orders/${id}`, permission: JOB_VIEW },
  "approval-memo": { label: "Memo", path: "/adjustments", permission: "waterworks:Adjustment:View" },
  "approval-discount": { label: "Discount", path: "/discounts", permission: "waterworks:Discount:View" },
  "approval-connection": { label: "New connection", path: "/applications", permission: "waterworks:Service Application:View" },
  "approval-disconnection": { label: "Disconnection order", path: "/disconnections", permission: "waterworks:Disconnection:View" },
  "approval-transfer": { label: "Connection transfer", path: "/transfers", permission: "waterworks:Service Application:View" },
};
