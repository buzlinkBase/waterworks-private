export type ApprovalType = "Memo" | "Discount" | "Connection" | "Disconnection" | "Transfer" | "JobOrder";

export const APPROVAL_TYPES: { value: ApprovalType; label: string; hasAmount: boolean; permission: string }[] = [
  { value: "Memo", label: "Credit and debit memos", hasAmount: true, permission: "waterworks:Adjustment:Approve" },
  { value: "Discount", label: "Discounts", hasAmount: false, permission: "waterworks:Discount:Approve" },
  { value: "Connection", label: "New connections", hasAmount: true, permission: "waterworks:Service Application:Approve" },
  { value: "Disconnection", label: "Disconnections", hasAmount: true, permission: "waterworks:Disconnection:Approve" },
  { value: "Transfer", label: "Connection transfers", hasAmount: true, permission: "waterworks:Service Application:Approve" },
  { value: "JobOrder", label: "Job orders", hasAmount: true, permission: "waterworks:Job Order:Approve" },
];

export const APPROVE_PERMISSIONS = [...new Set(APPROVAL_TYPES.map((t) => t.permission))];

/** Where a waiting request stands, for the person looking at it. */
export interface ApprovalInfo {
  step: number; steps: number; stepLabel: string; waitingFor: string[]; canDecide: boolean; canDecline: boolean; isOverride: boolean; noteRequired: boolean;
}

export interface ApprovalRules { ownerAdminOverride: boolean; reminderHours: number }

export interface ApprovalItem {
  type: "Adjustment" | "Discount" | "Connection" | "Disconnection" | "Transfer" | "JobOrder"; id: string; title: string; detail: string; amount: number | null; requestedBy: string; requestedAt: string;
  waitingHours: number; overdue: boolean; step: string; path: string; waitingFor: string[]; canDecide: boolean; isOverride: boolean;
}
export interface ApprovalInbox { count: number; overdue: number; items: ApprovalItem[] }

export interface Approver { kind: "Role" | "Person" | "Permission"; roleName: string | null; userId: string | null; permissionAction: string | null }
export interface WorkflowStep {
  name: string | null; minApprovals: number; noteRequired: boolean; remindAfterHours: number | null; remindRepeatHours: number | null;
  escalateAfterHours: number | null; escalateToUserId: string | null; approvers: Approver[];
}
export interface WorkflowRequest { type: ApprovalType; name: string; minAmount: number; isActive: boolean; steps: WorkflowStep[] }
export interface Workflow extends WorkflowRequest { id: string; waiting: number }

export interface ApprovalOptions { members: { userId: string; name: string; types: ApprovalType[] }[]; roles: string[] }

export interface Delegation { id: string; fromUserId: string; fromName: string; toUserId: string; toName: string; startDate: string; endDate: string; active: boolean; canRemove: boolean }
export interface DelegationRequest { fromUserId: string | null; toUserId: string; startDate: string; endDate: string }
