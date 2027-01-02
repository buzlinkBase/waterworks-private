import type { ApprovalInfo } from "@/app/modules/approvals/models/approval.model";
import type { PagedResult } from "@/shared/models/paged-result.model";

export type DiscountMethod = "Percent" | "Fixed";
export type EnrollmentStatus = "Pending" | "Approved" | "Rejected" | "Revoked" | "Expired";

export interface DiscountType {
  id: string; code: string; name: string; method: DiscountMethod; value: number; maxConsumption: number | null;
  requiredDocuments: string[]; validityMonths: number; isActive: boolean; requiresIdNumber?: boolean; legalBasis?: string | null; exemptsVat?: boolean;
}
export type DiscountTypeRequest = Omit<DiscountType, "id">;

export interface Enrollment {
  id: string; consumerId: string; accountNo: string; consumerName: string; discountTypeId: string; typeName: string; status: EnrollmentStatus;
  requiredDocuments: string[]; documentsReceived: string[]; missingDocuments: string[];
  validFrom: string | null; validTo: string | null; daysLeft: number | null; endsSoon: boolean;
  notes: string | null; requestedBy: string; decidedAt: string | null; decidedBy: string | null; decisionReason: string | null; approval: ApprovalInfo | null;
  idNumber: string | null; beneficiaryName: string | null;
  /** What was chosen for this consumer; null follows the discount. `noVat` is what comes of it. */
  vatExempt: boolean | null; noVat: boolean;
}
export type EnrollmentPage = PagedResult<Enrollment>;
export interface EnrollmentQuery { search?: string; status?: string; endingSoon?: boolean; page: number; pageSize: number }
