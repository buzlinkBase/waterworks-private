export interface MonthPoint { month: string; billed: number; collected: number; consumption: number; efficiency: number | null }
export interface BreakdownItem { name: string; amount: number; consumption: number; bills: number }
export interface BucketItem { label: string; amount: number }
export interface DelinquentItem { consumerId: string; accountNo: string; name: string; route: string; total: number; oldest: number }
export interface ConsumerCounts { active: number; disconnected: number; closed: number; applicants: number }

export interface Analytics {
  from: string; to: string;
  months: MonthPoint[];
  billed: number; collected: number; consumption: number; efficiency: number | null;
  byClassification: BreakdownItem[]; byZone: BreakdownItem[]; byChannel: BreakdownItem[];
  arrears: BucketItem[]; arrearsTotal: number;
  topDelinquent: DelinquentItem[];
  consumers: ConsumerCounts;
  billCount: number; averageBill: number; averageUse: number; payers: number; paymentCount: number; averagePayment: number;
  previous: PreviousTotals | null;
}

export interface PreviousTotals { from: string; to: string; billed: number; collected: number; consumption: number; efficiency: number | null }
export interface CountItem { name: string; count: number }
export interface ZoneItem { zoneId: string; zone: string; barangay: string; active: number; billed: number; collected: number; efficiency: number | null; consumption: number; owed: number }

export interface AnalyticsDetails {
  onTime: { month: string; due: number; onTime: number; percent: number | null }[];
  billsDue: number; billsOnTime: number; onTimePercent: number | null;
  makeup: BucketItem[]; discountsGiven: number;
  zones: ZoneItem[];
  arrearsByRoute: BucketItem[];
  useBands: CountItem[];
  readings: { month: string; read: number; unread: number; percent: number | null }[];
  unreadReasons: CountItem[]; readingFlags: CountItem[];
  service: { month: string; newConnections: number; disconnected: number; reconnected: number }[];
}

export interface DashboardZone { name: string; metered: number; read: number }
export interface DashboardPeriod { name: string; metered: number; read: number; readPercent: number; draftBills: number; postedBills: number; zones: DashboardZone[] }
export interface RecentPayment { receiptNumber: string; consumer: string; channel: string; date: string; amount: number }

export interface Dashboard {
  consumers: ConsumerCounts;
  period: DashboardPeriod | null;
  collectedToday: number; paymentsToday: number; collectedMonth: number;
  outstanding: number; overdue: number;
  pendingApprovals: number; openDisputes: number; pendingMemos: number;
  recentPayments: RecentPayment[];
}

export const REPORTS_VIEW_PERMISSION = "waterworks:Water Reports:View";
