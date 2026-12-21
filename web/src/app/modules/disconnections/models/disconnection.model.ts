import type { ApprovalInfo } from "@/app/modules/approvals/models/approval.model";
import type { PagedResult } from "@/shared/models/paged-result.model";

export type OrderStatus = "Pending" | "Approved" | "Disconnected" | "Reconnecting" | "Reconnected" | "Rejected" | "Cancelled";

export interface Rules { minAmount: number; reconnectionFee: number; noticeDays: number; noDisconnectDays: string | null }
export interface Candidate {
  consumerId: string; accountNo: string; name: string; address: string | null; routeName: string; overdueBills: number; amountDue: number;
  oldestDisconnectionDate: string; daysPast: number; balance: number;
}
export interface Order {
  id: string; orderNumber: string; consumerId: string; accountNo: string; consumerName: string; address: string | null; status: OrderStatus; reason: string;
  amountDue: number; overdueBills: number; notes: string | null; requestedBy: string; requestedAt: string; isMine: boolean; approval: ApprovalInfo | null;
  decidedBy: string | null; decidedAt: string | null; decisionReason: string | null; disconnectedOn: string | null; disconnectedBy: string | null; finalReading: number | null;
  reconnectionFee: number; reconnectedOn: string | null; reconnectedBy: string | null; balance: number;
}
export type OrderPage = PagedResult<Order>;
export interface OrderQuery { search?: string; status?: string; page: number; pageSize: number }
