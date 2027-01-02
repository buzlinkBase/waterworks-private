import type { PagedResult } from "@/shared/models/paged-result.model";

export interface Channel {
  id: string; code: string; name: string; isCash: boolean;
  /** A payment app: its payments are uploaded, not received at the counter. */
  isBiller: boolean;
}
export interface ChannelTotal { channelId: string; name: string; isCash: boolean; count: number; amount: number }

export interface Session {
  id: string; cashierUserId: string; cashierName: string; businessDate: string; openedAt: string; closedAt: string | null;
  status: "Open" | "Closed"; openingFloat: number; payments: number; cashCollected: number; cashReversed: number; expectedCash: number;
  countedCash: number | null; variance: number | null; notes: string | null; channels: ChannelTotal[];
}

export interface ConsumerHit { id: string; accountNo: string; name: string; address: string | null; state: string; meterNo: string | null; balance: number }
export interface OpenItem {
  ledgerEntryId: string; date: string; description: string; reference: string | null; charged: number; open: number;
  /** The bill it came from; null for anything else, such as an opening balance. */
  billId: string | null;
  isPenalty: boolean;
  /** What its bill earns when all of it is paid by `earlyUntil`; 0 when it can't be earned any more. */
  earlyDiscount: number; earlyUntil: string | null;
}
export interface Due {
  consumerId: string; accountNo: string; name: string; address: string | null; state: string; balance: number; advanceCredit: number; openItems: OpenItem[];
}

export interface ReceiveRequest {
  consumerId: string; channelId: string; amount: number; transactionDate?: string | null; reference?: string | null; payorName?: string | null; idempotencyKey: string;
}

export interface Payment {
  id: string; receiptNumber: string; consumerId: string; accountNo: string; consumerName: string; channelName: string; isCash: boolean;
  transactionDate: string; amount: number; advanceAmount: number; reference: string | null; payorName: string | null; status: "Posted" | "Reversed";
  receivedBy: string; receivedAt: string; allocations: { description: string; amount: number }[]; balanceAfter: number | null;
  reversedAt: string | null; reversalReason: string | null; repeated: boolean; isBiller: boolean;
  /** The early payment discount this payment earned, credited for the next bill. */
  earlyPaymentCredit: number;
}

export interface PaymentQuery { from?: string; to?: string; channelId?: string; search?: string; state?: "Posted" | "Reversed"; page: number; pageSize: number }
export type PaymentPage = PagedResult<Payment>;

export interface CollectionReport {
  from: string; to: string; count: number; total: number;
  byChannel: { channelName: string; count: number; amount: number }[];
  rows: { date: string; channelName: string; cashierName: string; count: number; amount: number }[];
}
