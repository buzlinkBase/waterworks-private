import type { ApprovalInfo } from "@/app/modules/approvals/models/approval.model";
import type { PagedResult } from "@/shared/models/paged-result.model";

export type OrderStatus = "Pending" | "Approved" | "Disconnected" | "Reconnecting" | "Reconnected" | "Rejected" | "Cancelled";

export type DisconnectionReason = "UnpaidBills" | "ConsumerRequest" | "Violation" | "AlreadyDisconnected";
export type VisitResult = "NobodyHome" | "NoAccess" | "Paid" | "Other";

export interface Visit { id: string; on: string; result: VisitResult; note: string | null; recordedBy: string }
export interface Notice {
  consumerId: string; accountNo: string; name: string; address: string | null; routeName: string; amountDue: number; balance: number;
  bills: { billNumber: string; period: string; dueDate: string; open: number }[];
  /** The first day the service may be cut. */
  cutFrom: string;
}
/** What cutting the service would charge for the water used since the last bill. */
export interface FinalCharge { needsReading: boolean; meterNo: string | null; billedUpTo: number; lastReading: number; usage: number; lines: { description: string; amount: number }[]; amount: number; balanceAfter: number }
export interface DisconnectBody { on: string | null; finalReading: number | null; unreadableReason: string | null }

export interface Rules { minAmount: number; reconnectionFee: number; noticeDays: number; noDisconnectDays: string | null; promiseDays: number }
export interface Candidate {
  consumerId: string; accountNo: string; name: string; address: string | null; routeName: string; overdueBills: number; amountDue: number;
  oldestDisconnectionDate: string; daysPast: number; balance: number;
  /** The last day they promised to pay by, when they did not. */
  brokenPromise: string | null;
}
export type PromiseStatus = "Waiting" | "Kept" | "Broken" | "Cancelled";
/** A consumer's word that they will pay by a day. Holds: it keeps them off the disconnection list now. */
export interface PaymentPromise {
  id: string; consumerId: string; accountNo: string; consumerName: string; promisedOn: string; amount: number; paid: number; status: PromiseStatus; holds: boolean;
  note: string | null; recordedOn: string; recordedBy: string; cancelledAt: string | null; cancelledBy: string | null;
}
export interface PromiseBody { promisedOn: string; amount: number; note: string | null }
export interface Order {
  id: string; orderNumber: string; consumerId: string; accountNo: string; consumerName: string; address: string | null; status: OrderStatus; reason: string;
  amountDue: number; overdueBills: number; notes: string | null; requestedBy: string; requestedAt: string; isMine: boolean; approval: ApprovalInfo | null;
  decidedBy: string | null; decidedAt: string | null; decisionReason: string | null; disconnectedOn: string | null; disconnectedBy: string | null; finalReading: number | null;
  reconnectionFee: number; reconnectedOn: string | null; reconnectedBy: string | null; balance: number;
  reasonKind: DisconnectionReason; consumerState: string;
  /** While an order for unpaid bills waits: what is overdue now, 0 once paid. */
  overdueNow: number | null;
  unreadableReason: string | null; finalUsage: number; finalCharge: number; finalChargeDetail: string | null;
  reconnectionRequestedBy: string | null; reconnectionRequestedAt: string | null; visits: Visit[];
  /** A consumer's request: who applied, and the first day the service may be cut. */
  appliedBy: string | null; wantedOn: string | null;
}
/** An order for one consumer. Detail, appliedBy and wantedOn are for a consumer's request. */
export interface ConsumerOrderBody { reason: DisconnectionReason; notes: string | null; detail: string | null; appliedBy: string | null; wantedOn: string | null }
export type OrderPage = PagedResult<Order>;
export interface OrderQuery { consumerId?: string; search?: string; status?: string; page: number; pageSize: number }
