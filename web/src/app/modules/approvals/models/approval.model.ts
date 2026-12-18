export interface ApprovalRules { secondApprovalAmount: number; reminderHours: number }
export interface ApprovalItem {
  type: "Adjustment" | "Discount"; id: string; title: string; detail: string; amount: number | null; requestedBy: string; requestedAt: string;
  waitingHours: number; overdue: boolean; step: string; path: string;
}
export interface ApprovalInbox { count: number; overdue: number; items: ApprovalItem[] }
