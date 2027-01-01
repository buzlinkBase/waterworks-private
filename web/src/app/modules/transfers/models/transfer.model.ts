import type { ApprovalInfo } from "@/app/modules/approvals/models/approval.model";
import type { PagedResult } from "@/shared/models/paged-result.model";

export type TransferStatus = "ForInspection" | "ForApproval" | "Approved" | "Completed" | "Rejected" | "Cancelled";
/** Relocation: elsewhere on the same property. NewSite: another address. */
export type TransferKind = "Relocation" | "NewSite";
export type TransferStep = "Always" | "NewSiteOnly" | "Never";
export type UnpaidRule = "Everything" | "OverdueOnly" | "Nothing";

export interface TransferRules {
  inspection: TransferStep; approval: TransferStep; unpaid: UnpaidRule; allowException: boolean; payChargesFirst: boolean;
  relocationFee: number; transferFee: number; allowDisconnected: boolean; chargeUsageAtMove: boolean; documents: string[]; documentsRequired: boolean;
}

export interface TransferChargeLine { description: string; amount: number }
export interface TransferCharge extends TransferChargeLine { id: string; isStandard: boolean; paid: boolean }

/** owed and chargesOpen are what still has to be paid before the move. */
export interface Transfer {
  id: string; transferNumber: string; status: TransferStatus; kind: TransferKind; consumerId: string; accountNo: string; consumerName: string; consumerState: string;
  fromAddress: string | null; fromRouteName: string; toAddress: string | null; toRouteId: string; toRouteName: string; toLatitude: number | null; toLongitude: number | null;
  reason: string; appliedBy: string | null; wantedOn: string | null; documents: string[]; missingDocuments: string[];
  owedWhenRequested: number; unpaidException: string | null; requestedBy: string; requestedAt: string; isMine: boolean;
  inspectedOn: string | null; inspectedBy: string | null; inspectionNotes: string | null; decidedBy: string | null; decidedAt: string | null; decisionReason: string | null;
  movedOn: string | null; movedBy: string | null; moveNotes: string | null; moveReading: number | null; unreadableReason: string | null; newMeterNo: string | null;
  lastUsage: number | null; lastCharge: number | null;
  charges: TransferCharge[]; chargesTotal: number; chargesOpen: number; owed: number; blockers: string[]; approval: ApprovalInfo | null;
}
export type TransferPage = PagedResult<Transfer>;
/** status "Open" means still in progress. */
export interface TransferQuery { search?: string; status?: string; page: number; pageSize: number }

/** blocker: why this consumer can't be transferred now. */
export interface TransferCheck { owed: number; balance: number; blocker: string | null }

export interface TransferRequest {
  consumerId: string; kind: TransferKind; toAddress: string | null; toRouteId: string | null; toLatitude: number | null; toLongitude: number | null;
  reason: string; appliedBy: string | null; wantedOn: string | null; documents: string[]; charges: TransferChargeLine[]; unpaidException: string | null;
}
export interface TransferInspectRequest { passed: boolean; notes: string; inspectedOn: string | null; latitude: number | null; longitude: number | null; charges: TransferChargeLine[] }
export interface MoveRequest {
  on: string | null; reading: number | null; unreadableReason: string | null; newMeterId: string | null; newMeterReading: number; oldMeterDefective: boolean; notes: string | null;
}
export interface MovePreview {
  blockers: string[]; meterNo: string | null; chargesUsage: boolean; billedUpTo: number; lastReading: number; usage: number; lines: TransferChargeLine[]; amount: number;
}
