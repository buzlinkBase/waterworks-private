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
