import type { ApprovalInfo } from "@/app/modules/approvals/models/approval.model";
import type { PagedResult } from "@/shared/models/paged-result.model";

export type MemoKind = "Credit" | "Debit";
export type Category = "BillingError" | "PenaltyWaiver" | "Dispute" | "Goodwill" | "Other" | "ConnectionFeeWaiver";
export type AdjustmentStatus = "Pending" | "PartlyApproved" | "Approved" | "Rejected" | "Cancelled";

export interface Adjustment {
  id: string; consumerId: string; accountNo: string; consumerName: string; billId: string | null; billNumber: string | null;
  kind: MemoKind; category: Category; amount: number; reason: string; status: AdjustmentStatus; memoNumber: string | null;
  requestedBy: string; requestedAt: string; decidedBy: string | null; decidedAt: string | null; decisionReason: string | null; entryDate: string | null; isMine: boolean; requiresSecondApproval: boolean; firstApprovedBy: string | null; approval: ApprovalInfo | null;
}
export type AdjustmentPage = PagedResult<Adjustment>;
export interface AdjustmentQuery { search?: string; status?: AdjustmentStatus; kind?: MemoKind; page: number; pageSize: number }
export interface BillOption { id: string; billNumber: string; periodName: string; currentCharges: number; totalDue: number; creditable: number }
export interface AdjustmentRequest { consumerId: string; billId: string | null; kind: MemoKind; category: Category; amount: number; reason: string }

/** Asked for from a new connection (New connections › Waive fees), not from the memo form. */
export const APPLICATION_ONLY_CATEGORIES: readonly Category[] = ["ConnectionFeeWaiver"];

export const CATEGORY_LABEL: Record<Category, string> = {
  BillingError: "Billing error", PenaltyWaiver: "Penalty waiver", Dispute: "Dispute", Goodwill: "Goodwill", Other: "Other", ConnectionFeeWaiver: "Connection fee waiver",
};
