import type { ApprovalInfo } from "@/app/modules/approvals/models/approval.model";
import type { PagedResult } from "@/shared/models/paged-result.model";

export type ApplicationStatus = "Applied" | "Inspected" | "Approved" | "Installed" | "Completed" | "Rejected" | "Cancelled";

export interface Fee { id: string; feeTypeId: string; code: string; name: string; amount: number; isDeposit: boolean; classificationId: string | null; classificationName: string | null; isActive: boolean }
export type FeeRequest = Pick<Fee, "feeTypeId" | "amount" | "classificationId" | "isActive">;

/** waiver: Pending while a waiver of the fee waits for approval, Waived once approved. */
export interface ApplicationFee { id: string; description: string; amount: number; isDeposit: boolean; paid: boolean; waiver: "Pending" | "Waived" | null }
/** The latest waiver asked for: a connection fee waiver credit memo. */
export interface FeeWaiver {
  adjustmentId: string; status: "Pending" | "PartlyApproved" | "Approved" | "Rejected" | "Cancelled"; amount: number; reason: string; memoNumber: string | null;
  requestedBy: string; requestedAt: string; decidedBy: string | null; decisionReason: string | null; isMine: boolean;
}
export interface Application {
  id: string; applicationNumber: string; status: ApplicationStatus; applicantName: string; address: string | null; contactNo: string | null; email: string | null;
  classificationId: string; classificationName: string; routeId: string; routeName: string; requestedMeterSize: string | null; notes: string | null;
  requestedBy: string; requestedAt: string; isMine: boolean; approval: ApprovalInfo | null;
  inspectedOn: string | null; inspectedBy: string | null; inspectionPassed: boolean | null; inspectionNotes: string | null; latitude: number | null; longitude: number | null;
  decidedBy: string | null; decidedAt: string | null; decisionReason: string | null;
  consumerId: string | null; accountNo: string | null; meterId: string | null; meterNo: string | null; installedOn: string | null; initialReading: number | null;
  feesTotal: number; depositTotal: number; feesOpen: number; feesPaid: boolean; fees: ApplicationFee[]; feeWaiver: FeeWaiver | null;
  /** An account the applicant already has; the new one is linked to it at approval. */
  existingConsumerId: string | null; existingAccountNo: string | null;
  /** The neighbor it is read after; null puts it last on the route. */
  afterConsumerId: string | null; afterConsumerName: string | null;
  /** The account made at approval is not charged E-VAT. */
  vatExempt: boolean;
}
export type ApplicationPage = PagedResult<Application>;
export interface ApplicationQuery { search?: string; status?: string; page: number; pageSize: number }
export interface ApplyRequest { applicantName: string; address: string | null; contactNo: string | null; email: string | null; classificationId: string; routeId: string; requestedMeterSize: string | null; notes: string | null; existingConsumerId: string | null; afterConsumerId: string | null; vatExempt: boolean }
export interface InspectRequest {
  passed: boolean; notes: string; inspectedOn: string | null; latitude: number | null; longitude: number | null;
  /** Null keeps the neighbor the application says; an `afterConsumerId` of null puts it last. */
  place: { afterConsumerId: string | null } | null;
}
export interface FeeWaiverRequest { feeIds: string[]; reason: string }
export interface InstallRequest { meterId: string; installedOn: string | null; initialReading: number }
