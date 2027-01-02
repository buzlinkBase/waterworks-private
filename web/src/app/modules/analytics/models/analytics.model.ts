/** The Analytics pages, as the API names them (`analytics/{area}`). */
export type AnalyticsArea = "billing" | "collections" | "receivables" | "water" | "service" | "corrections" | "approvals" | "classifications" | "maintenance";
export type AnalyticsUnit = "Count" | "Percent" | "Days" | "Currency" | "Volume" | "Hours";

/** Dates are inclusive, YYYY-MM-DD. */
export interface AnalyticsFilter { from: string; to: string; zoneId?: string; classificationId?: string }

/** Which figure to open: a headline or series, or a breakdown with one of its rows. */
export interface AnalyticsDrill { figure: string; key?: string; month?: string }

export interface AnalyticsKpi {
  key: string; label: string;
  /** Null when there is nothing to work it out from. */
  value: number | null;
  /** The equally long period just before; null when there is none. */
  previous: number | null;
  unit: AnalyticsUnit;
  /** How things stand today, whatever period was chosen. */
  isNow: boolean;
}
/** A series of the charts, or a column of a breakdown. */
export interface AnalyticsColumn { key: string; label: string; unit: AnalyticsUnit }
/** One month ("2026-12"). A series with nothing to work it out from is left out. */
export interface AnalyticsPoint { period: string; values: Record<string, number> }
export interface AnalyticsRow { key: string; label: string; values: Record<string, number> }
export interface AnalyticsBreakdown { key: string; title: string; columns: AnalyticsColumn[]; rows: AnalyticsRow[] }
export interface AnalyticsResult {
  from: string; to: string; kpis: AnalyticsKpi[]; seriesDefinitions: AnalyticsColumn[]; series: AnalyticsPoint[]; breakdowns: AnalyticsBreakdown[];
}

/** One bill, payment, order or consumer behind a figure. */
export interface AnalyticsRecord {
  kind: string; id: string;
  /** Whose page it opens. Null when it is about no consumer yet. */
  consumerId: string | null;
  number: string; date: string | null; description: string; state: string | null;
  /** What it adds to the figure. Null when the figure is not a sum. */
  amount: number | null;
  note: string | null;
}
/** `records` holds the first 500; the totals count them all. `unit` is what the amounts are. */
export interface AnalyticsRecords { records: AnalyticsRecord[]; total: number; totalAmount: number | null; unit: AnalyticsUnit }

export interface ConsumerCounts { active: number; disconnected: number; closed: number; applicants: number }
export interface DashboardZone { name: string; metered: number; read: number }
export interface DashboardPeriod { id: string; name: string; metered: number; read: number; readPercent: number; draftBills: number; postedBills: number; zones: DashboardZone[] }
export interface RecentPayment { id: string; receiptNumber: string; consumerId: string; consumer: string; channel: string; date: string; amount: number }

export interface Dashboard {
  consumers: ConsumerCounts;
  period: DashboardPeriod | null;
  collectedToday: number; paymentsToday: number; collectedMonth: number;
  outstanding: number; overdue: number;
  pendingApprovals: number; openDisputes: number; pendingMemos: number;
  recentPayments: RecentPayment[];
  /** The location's date, which the browser's may differ from. */
  today: string;
}
