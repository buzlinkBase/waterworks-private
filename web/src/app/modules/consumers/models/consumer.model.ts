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
}

export interface LedgerLine {
  id: string; entryDate: string; kind: string; description: string; reference: string | null; debit: number; credit: number;
}

export interface ConsumerDetail {
  id: string; accountNo: string; name: string; address: string | null; contactNo: string | null; email: string | null; careOf: string | null;
  classificationId: string; classificationName: string;
  barangayId: string; barangayName: string; zoneId: string; zoneName: string; routeId: string; routeName: string;
  sequence: number; state: ConsumerState; latitude: number | null; longitude: number | null; notes: string | null;
  meters: MeterHistoryItem[]; balance: number | null; ledger: LedgerLine[] | null; penaltyExempt: boolean; vatExempt: boolean; flatRateAmount: number | null;
}

export interface ConsumerRequest {
  accountNo: string | null; name: string; address: string | null; contactNo: string | null; email: string | null; careOf: string | null;
  classificationId: string; routeId: string; sequence: number | null; latitude: number | null; longitude: number | null; notes: string | null; penaltyExempt: boolean; vatExempt: boolean; flatRateAmount?: number | null;
  opening?: OpeningEntryRequest | null;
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
}
export interface CloseAccountRequest { reason: string; closedOn: string | null; finalReading: number | null; defective: boolean }
export interface ClosureDto {
  id: string; consumerId: string; closedOn: string; reason: string; balanceBefore: number; depositHeld: number;
  depositApplied: number; depositRefunded: number; finalReading: number | null; closedBy: string;
}

export interface ActivityPayment { id: string; date: string; receiptNumber: string; amount: number; status: string }
export interface ActivityMemo { id: string; memoNumber: string | null; kind: string; amount: number; reason: string; status: string; createdAt: string }
export interface ActivityDiscount { id: string; name: string; status: string; validFrom: string | null; validTo: string | null }
export interface ActivityApplication { id: string; applicationNumber: string; status: string; createdAt: string }
export interface ActivityOrder { id: string; orderNumber: string; status: string; amountDue: number; createdAt: string }
export interface ConsumerActivity {
  payments: ActivityPayment[] | null; memos: ActivityMemo[] | null; discounts: ActivityDiscount[] | null;
  applications: ActivityApplication[] | null; orders: ActivityOrder[] | null;
}
