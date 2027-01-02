import type { RemoveMeterPreview } from "@/app/modules/meters/models/meter.model";
import type { PagedResult } from "@/shared/models/paged-result.model";

export type ConsumerState = "Active" | "Disconnected" | "Closed" | "Applicant";

export interface ConsumerListItem {
  id: string; accountNo: string; name: string; address: string | null; classificationName: string;
  barangayName: string; zoneName: string; routeName: string; sequence: number; state: ConsumerState;
  meterNo: string | null; balance: number | null;
}

export interface MeterHistoryItem {
  assignmentId: string; meterId: string; meterNo: string; brandName: string | null; size: string | null;
  fromDate: string; toDate: string | null; initialReading: number; finalReading: number | null;
  /** Charged for the usage since the last bill when it was taken off. */
  lastCharge: number | null; unreadableReason: string | null;
}

export interface LedgerLine {
  id: string; entryDate: string; kind: LedgerKind; description: string; reference: string | null; debit: number; credit: number;
}

export type LedgerKind = "Opening" | "Bill" | "Payment" | "Penalty" | "Adjustment" | "Reversal" | "Fee" | "EarlyPayment";
export interface LedgerFilter { from?: string; to?: string; kind?: LedgerKind; search?: string }
export interface LedgerQuery extends LedgerFilter { page: number; pageSize: number }
export type LedgerPage = PagedResult<LedgerLine>;

/** Another account of the same owner. */
export interface ConnectionItem {
  id: string; accountNo: string; name: string; address: string | null; classificationName: string; state: ConsumerState;
  meterNo: string | null; balance: number | null;
}

export interface ConsumerDetail {
  id: string; accountNo: string; name: string; address: string | null; contactNo: string | null; email: string | null; careOf: string | null;
  classificationId: string; classificationName: string;
  barangayId: string; barangayName: string; zoneId: string; zoneName: string; routeId: string; routeName: string;
  sequence: number; state: ConsumerState; latitude: number | null; longitude: number | null; notes: string | null;
  meters: MeterHistoryItem[]; balance: number | null; hasOpeningBalance: boolean | null; penaltyExempt: boolean; vatExempt: boolean; flatRateAmount: number | null;
  /** No emails about water interruptions. On by default. */
  noInterruptionEmails: boolean;
  connections: ConnectionItem[];
}

export interface ConsumerRequest {
  accountNo: string | null; name: string; address: string | null; contactNo: string | null; email: string | null; careOf: string | null;
  classificationId: string; routeId: string; sequence: number | null; latitude: number | null; longitude: number | null; notes: string | null; penaltyExempt: boolean; vatExempt: boolean; flatRateAmount?: number | null; noInterruptionEmails?: boolean;
  opening?: OpeningEntryRequest | null;
  /** Only when adding: an account of the same owner, to link the new one to. */
  connectionOfId?: string | null;
  /** Puts the consumer right after this one of the same route, in place of a sequence. */
  afterConsumerId?: string | null;
}

export interface OpeningEntryRequest {
  meterNo: string | null; brandId: string | null; meterSize: string | null; lastReading: number | null; lastReadingDate: string | null;
  balance: number | null; balanceDate: string | null;
}

export interface ConsumerQuery {
  search?: string; barangayId?: string; zoneId?: string; routeId?: string; classificationId?: string; state?: ConsumerState;
  page: number; pageSize: number;
}

export interface OpeningBalanceRequest { date: string; amount: number; description: string | null }
export interface AssignMeterRequest { meterId: string; fromDate: string; initialReading: number }

export type ConsumerPage = PagedResult<ConsumerListItem>;

export interface ClosurePreview {
  consumerId: string; accountNo: string; name: string; state: string; balance: number; depositHeld: number; depositApplied: number;
  depositRefund: number; stillOwed: number; draftBills: number; hasMeter: boolean; canClose: boolean; blocker: string | null;
  /** The usage since the last bill, which closing charges. Null without a meter. balance doesn't include it. */
  meter: RemoveMeterPreview | null;
}
export interface CloseAccountRequest { reason: string; closedOn: string | null; finalReading: number | null; defective: boolean; unreadableReason: string | null }
export interface ClosureDto {
  id: string; consumerId: string; closedOn: string; reason: string; balanceBefore: number; depositHeld: number;
  depositApplied: number; depositRefunded: number; finalReading: number | null; closedBy: string;
}

export interface ActivityPayment { id: string; date: string; receiptNumber: string; amount: number; status: string }
export interface ActivityMemo { id: string; memoNumber: string | null; kind: string; amount: number; reason: string; status: string; createdAt: string }
export interface ActivityDiscount { id: string; name: string; status: string; validFrom: string | null; validTo: string | null }
export interface ActivityApplication { id: string; applicationNumber: string; status: string; createdAt: string }
export interface ActivityTransfer { id: string; transferNumber: string; status: string; fromAddress: string | null; toAddress: string | null; movedOn: string | null; createdAt: string }
export interface ActivityOrder { id: string; orderNumber: string; status: string; amountDue: number; createdAt: string }
export interface ActivityRequest { id: string; requestNumber: string; problemType: string; description: string; status: string; reportedAt: string; jobOrderId: string | null; jobNumber: string | null }
export interface ActivityJob { id: string; jobNumber: string; problemType: string; description: string; status: string; reportedAt: string; doneAt: string | null; isChargeable: boolean }
/** Each part is null for someone who may not see it. */
export interface ConsumerActivity {
  payments: ActivityPayment[] | null; memos: ActivityMemo[] | null; discounts: ActivityDiscount[] | null;
  applications: ActivityApplication[] | null; orders: ActivityOrder[] | null; transfers: ActivityTransfer[] | null;
  requests: ActivityRequest[] | null; jobs: ActivityJob[] | null;
}
