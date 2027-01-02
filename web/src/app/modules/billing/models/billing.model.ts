import type { PagedResult } from "@/shared/models/paged-result.model";

export type BillRunScope = "Location" | "Barangay" | "Zone" | "Route";
export type BillState = "Draft" | "Posted" | "Released";
export type RunStatus = "Draft" | "Posted" | "Released" | "No bills";

export interface BoardZoneRow {
  zoneId: string; zoneName: string; barangayName: string; hasSchedule: boolean;
  readingFrom: string | null; readingTo: string | null; billDate: string | null;
  consumers: number; withMeter: number; read: number; approved: number; flagged: number; unread: number; rejected: number;
  drafts: number; posted: number; released: number; exceptions: number;
}

export interface RunSummary {
  id: string; periodId: string; periodName: string; scope: BillRunScope; scopeId: string | null; scopeName: string;
  generatedAt: string; status: RunStatus; drafts: number; posted: number; released: number; exceptions: number;
  /** `advanceLeft`: what consumers still hold in advance after these bills. It never lowers `totalDue`. */
  totalCharges: number; totalDue: number; advanceLeft: number;
}

export interface BillListItem {
  id: string; billNumber: string | null; consumerId: string; accountNo: string; consumerName: string; zoneName: string; routeName: string;
  previousReading: number; currentReading: number; consumption: number;
  currentCharges: number; previousBalance: number; totalDue: number; advanceLeft: number; state: BillState; warnings: string[];
}

export interface BillLine { kind: "Water" | "PreviousBalance" | "Discount" | "Penalty" | "Surcharge" | "ConsumerCharge" | "EarlyPayment"; description: string; quantity: number; rate: number; amount: number }

export interface PreviousBill { billDate: string; dueDate: string; periodFrom: string; periodTo: string; previousReading: number; currentReading: number; consumption: number }

export interface BillDetail {
  id: string; billNumber: string | null; state: BillState; periodName: string; consumerId: string; accountNo: string; consumerName: string; address: string | null;
  classification: string; barangayName: string; zoneName: string; routeName: string; meterNo: string | null;
  previousReading: number; currentReading: number; consumption: number; readOn: string | null; rateSetName: string;
  billDate: string; dueDate: string; penaltyDate: string; disconnectionDate: string;
  currentCharges: number; previousBalance: number; totalDue: number; warnings: string[]; lines: BillLine[];
  /** What is held in advance after this bill, and what is left to pay (never below zero). */
  advanceLeft: number; amountToPay: number;
  periodFrom: string; periodTo: string; previous: PreviousBill | null; coveredMonths: CoveredMonth[] | null;
  /** Who receives the bill for the consumer, as their record says now. */
  careOf: string | null;
}

export interface BillException { consumerId: string; accountNo: string; consumerName: string; routeName: string; kind: string; message: string; /** The later month whose bill caught up on this one. */ billedWith: string | null }
/** An earlier month a bill also charges, because it was never billed. `read`: it had its own reading. */
export interface CoveredMonth { name: string; usage: number; read: boolean }
/** What happens to a month a consumer was not billed for. */
export interface CatchUpRules { enabled: boolean; pricing: "ByMonth" | "Together" }
export interface PostResult { posted: number; totalCharges: number; totalDue: number }
export interface ReleaseResult { released: number }
/** `kept`: bills something was already done on (paid, corrected, contested), so they stay. */
export interface RemoveRunResult { removed: number; runRemoved: boolean; kept: { accountNo: string; consumerName: string; billNumber: string; reason: string }[] }
export interface BillQuery { search?: string; warningsOnly?: boolean; state?: BillState; page: number; pageSize: number }
export interface GenerateRequest { billingPeriodId: string; scope: BillRunScope; scopeId: string | null }
export interface BillSettings { header: string | null; footer: string | null; notice: string | null }
export type BillPage = PagedResult<BillListItem>;
