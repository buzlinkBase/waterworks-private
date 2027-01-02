import type { ApprovalInfo } from "@/app/modules/approvals/models/approval.model";
import type { PagedResult } from "@/shared/models/paged-result.model";

export type Priority = "Low" | "Normal" | "High" | "Emergency";
export type RequestSource = "Phone" | "WalkIn" | "TextMessage" | "SocialMedia" | "FieldStaff" | "Reading";
export type RequestStatus = "Open" | "InProgress" | "Resolved" | "Duplicate" | "NoAction";
export type JobKind = "Corrective" | "Preventive" | "Inspection";
export type JobStatus = "ForApproval" | "Ready" | "Assigned" | "InProgress" | "OnHold" | "Done" | "Closed" | "Rejected" | "Cancelled";
export type HoldReason = "Materials" | "Weather" | "NoAccess" | "Permit" | "Other";
export type LineKind = "Material" | "Labor" | "Other";
export type Timeliness = "None" | "OnTime" | "Soon" | "Late";
export type AssetKind = "Source" | "Pump" | "Tank" | "Valve" | "Hydrant" | "Main" | "Treatment" | "Other";
export type AssetCondition = "Good" | "Fair" | "Poor" | "OutOfService";
export type IntervalUnit = "Days" | "Weeks" | "Months";
export type InterruptionKind = "Planned" | "Emergency";
export type InterruptionStatus = "Scheduled" | "Ongoing" | "Restored" | "Cancelled";

// ── Rules and lists ──────────────────────────────────────────────────────────────────────────────

export interface MaintenanceRules {
  /** An estimate of at least this needs approval. 0: every job. Null: none. */
  approvalFrom: number | null;
  emergencyFirst: boolean; separateVerifier: boolean; checklistRequired: boolean; holdPauses: boolean;
  soonHours: number; nearbyMeters: number; repeatDays: number; causes: string[];
}

export interface Target { priority: Priority; responseHours: number; repairHours: number }
export interface ProblemTypeRequest { code: string; name: string; defaultPriority: Priority; isLeak: boolean; checklist: string[]; sortOrder: number; isActive: boolean; targets: Target[] }
export interface ProblemType extends ProblemTypeRequest { id: string }

export interface MaterialRequest { code: string; name: string; category: string | null; unit: string; unitCost: number; isActive: boolean }
export interface Material extends MaterialRequest { id: string }

/** Without a user id: someone who doesn't sign in. */
export interface CrewMember { userId: string | null; name: string | null; isLeader: boolean; hourlyRate: number }
export interface CrewRequest { name: string; notes: string | null; isActive: boolean; members: CrewMember[] }
export interface Crew extends CrewRequest { id: string; openJobs: number }
export interface FieldPerson { userId: string; name: string }

// ── Service requests ─────────────────────────────────────────────────────────────────────────────

/** Where a problem is. What is left out is filled in from the consumer or the asset. */
export interface PlaceRequest { consumerId: string | null; assetId: string | null; zoneId: string | null; address: string | null; latitude: number | null; longitude: number | null }

export interface ProblemReport extends PlaceRequest {
  problemTypeId: string; source: RequestSource; description: string; reporterName: string | null; reporterContact: string | null;
  /** Null: the problem type's own. */
  priority: Priority | null;
  /** Null: now. */
  reportedAt: string | null;
}

export interface ServiceRequest {
  id: string; requestNumber: string; status: RequestStatus; source: RequestSource; problemTypeId: string; problemType: string; priority: Priority; description: string;
  consumerId: string | null; accountNo: string | null; consumerName: string | null; assetId: string | null; assetName: string | null; zoneId: string | null; zoneName: string | null;
  address: string | null; latitude: number | null; longitude: number | null; reporterName: string; reporterContact: string | null; reportedAt: string; takenBy: string;
  acknowledgedAt: string | null; acknowledgedBy: string | null; jobOrderId: string | null; jobNumber: string | null; jobStatus: JobStatus | null;
  duplicateOfId: string | null; duplicateOf: string | null; resolvedAt: string | null; resolvedBy: string | null; resolution: string | null;
}
export type ServiceRequestPage = PagedResult<ServiceRequest>;
/** `status`: one of them, "Waiting" (nobody decided yet), "Open" (unfinished), or none for all. */
export interface ServiceRequestQuery { search?: string; status?: string; priority?: Priority; problemTypeId?: string; zoneId?: string; consumerId?: string; page: number; pageSize: number }

export interface SimilarQuery { problemTypeId?: string; consumerId?: string; assetId?: string; latitude?: number; longitude?: number; exceptId?: string }
/** An unfinished report or job that may be about the same problem. */
export interface SimilarProblem { kind: "request" | "job"; id: string; number: string; problemType: string; description: string; address: string | null; status: string; reportedAt: string; why: string }

// ── Job orders ───────────────────────────────────────────────────────────────────────────────────

export interface JobLineRequest {
  id: string | null; kind: LineKind; materialId: string | null; workerUserId: string | null; description: string | null; unit: string | null;
  /** Null on a material: its price in the list. */
  unitCost: number | null; planned: number; used: number;
}
export interface JobLine { id: string; kind: LineKind; materialId: string | null; workerUserId: string | null; description: string; unit: string; unitCost: number; planned: number; used: number; plannedCost: number; usedCost: number }

export interface JobOrderRequest extends PlaceRequest {
  problemTypeId: string; kind: JobKind; priority: Priority | null; description: string; contactName: string | null; contactNo: string | null;
  /** Null: the problem type's own when the job is made, unchanged when it is edited. */
  checklist: string[] | null; isChargeable: boolean;
  reportedAt?: string | null; parentJobId?: string | null; crewId?: string | null; technicianUserId?: string | null; scheduledOn?: string | null; requestIds?: string[];
}

export interface JobOrder {
  id: string; jobNumber: string; kind: JobKind; status: JobStatus; priority: Priority; problemTypeId: string; problemType: string; isLeak: boolean; description: string;
  consumerId: string | null; accountNo: string | null; consumerName: string | null; assetId: string | null; assetCode: string | null; assetName: string | null; zoneId: string | null; zoneName: string | null;
  address: string | null; latitude: number | null; longitude: number | null; contactName: string | null; contactNo: string | null;
  reportedAt: string; responseDueAt: string | null; repairDueAt: string | null; response: Timeliness; repair: Timeliness;
  crewId: string | null; crewName: string | null; technicianUserId: string | null; technicianName: string | null; scheduledOn: string | null; assignedAt: string | null; startedAt: string | null;
  holdReason: HoldReason | null; holdNote: string | null; holdStartedAt: string | null; holdHours: number;
  doneAt: string | null; verifiedAt: string | null; reworkCount: number; estimatedCost: number; actualCost: number; approvalSkipped: boolean; isChargeable: boolean;
  planId: string | null; planName: string | null; planDueOn: string | null; requests: number; requestedBy: string; requestedAt: string;
}
export type JobOrderPage = PagedResult<JobOrder>;
/** `status`: one of them, "Open" (unfinished), or none for all. */
export interface JobOrderQuery {
  search?: string; status?: string; priority?: Priority; kind?: JobKind; problemTypeId?: string; crewId?: string; zoneId?: string; consumerId?: string; assetId?: string;
  scheduledOn?: string; late?: boolean; unassigned?: boolean; mine?: boolean; page: number; pageSize: number;
}

export interface JobTask { id: string; description: string; doneAt: string | null; doneBy: string | null }
export interface JobEvent { id: string; at: string; by: string; action: string; fromState: JobStatus | null; toState: JobStatus; note: string | null }
export interface JobCharge {
  id: string; amount: number; description: string; bills: number | null; billed: number;
  /** Still owed of a charge made at once. Null for installments, which are paid with the bills. */
  unpaid: number | null; chargedOn: string; chargedBy: string; cancelledAt: string | null; cancelledBy: string | null; cancelReason: string | null;
}
export interface JobRequest { id: string; requestNumber: string; status: RequestStatus; reporterName: string; reporterContact: string | null; reportedAt: string; description: string }
export interface RelatedJob { id: string; jobNumber: string; status: JobStatus }

export interface JobOrderDetail {
  job: JobOrder; workHours: number | null; repairHours: number | null; startedBy: string | null; doneBy: string | null; cause: string | null; actionTaken: string | null; waterLost: number | null;
  oldMeterNo: string | null; oldMeterReading: number | null; newMeterNo: string | null; meterLastCharge: number | null; verifiedBy: string | null; verificationNote: string | null;
  approvedCost: number | null; decidedBy: string | null; decidedAt: string | null; decisionReason: string | null;
  /** False while the work isn't done, and for who recorded it when someone else has to check it. */
  canVerify: boolean;
  /** The meter on the consumer now. */
  meterNo: string | null; parent: RelatedJob | null; followUps: RelatedJob[];
  tasks: JobTask[]; lines: JobLine[]; events: JobEvent[]; charges: JobCharge[]; requests: JobRequest[]; approval: ApprovalInfo | null;
}

export interface AssignRequest { crewId: string | null; technicianUserId: string | null; scheduledOn: string | null; note: string | null }
/** `at` null: now. */
export interface StepRequest { at: string | null; note: string | null }
export interface HoldRequest extends StepRequest { reason: HoldReason }
export interface FinishRequest {
  cause: string | null; actionTaken: string; waterLost: number | null; at: string | null; isChargeable: boolean | null; assetCondition: AssetCondition | null;
  newMeterId: string | null; newMeterReading: number; oldReading: number | null; unreadableReason: string | null; oldMeterDefective: boolean;
}
export interface ChargeRequest { amount: number; description: string | null; bills: number | null }

export interface MaintenanceCounts { newRequests: number; open: number; late: number; emergencies: number; unassigned: number; onHold: number; toVerify: number; forApproval: number; interruptions: number }

// ── Assets, schedules, interruptions ─────────────────────────────────────────────────────────────

export interface AssetRequest {
  code: string; name: string; kind: AssetKind; condition: AssetCondition; zoneId: string | null; address: string | null; latitude: number | null; longitude: number | null;
  specification: string | null; manufacturer: string | null; serialNo: string | null; installedOn: string | null; lifeYears: number | null; cost: number | null; notes: string | null; isActive: boolean;
}
export interface Asset extends AssetRequest { id: string; zoneName: string | null; openJobs: number; jobs: number; failures: number; repairCost: number; lastJobAt: string | null; nextCareOn: string | null }
/** `all`: the inactive ones too. */
export interface AssetQuery { search?: string; kind?: AssetKind; condition?: AssetCondition; zoneId?: string; all?: boolean }

export interface PlanRequest {
  name: string; description: string | null; problemTypeId: string; assetId: string | null; zoneId: string | null; crewId: string | null; every: number; unit: IntervalUnit;
  /** Counted from the day the work was done instead of the day it was due. */
  fromCompletion: boolean; nextDueOn: string; leadDays: number; checklist: string[]; estimatedCost: number; isActive: boolean;
}
export interface Plan extends PlanRequest {
  id: string; problemType: string; assetName: string | null; zoneName: string | null; crewName: string | null;
  openJobId: string | null; openJobNumber: string | null; openJobDueOn: string | null; lastDoneAt: string | null;
}

export interface InterruptionRequest {
  kind: InterruptionKind; reason: string; zoneIds: string[]; startsAt: string; expectedEndAt: string; areas: string | null; advice: string | null; jobOrderId: string | null;
  /** Null: every active consumer of the zones. */
  consumersAffected: number | null; notes: string | null;
}
export interface Interruption {
  id: string; interruptionNumber: string; kind: InterruptionKind; status: InterruptionStatus; reason: string; areas: string | null; advice: string | null; jobOrderId: string | null; jobNumber: string | null;
  startsAt: string; expectedEndAt: string; restoredAt: string | null; hours: number | null; isLate: boolean; consumersAffected: number; recordedBy: string; notes: string | null;
  zones: { id: string; name: string; barangay: string }[];
}
export type InterruptionPage = PagedResult<Interruption>;
export interface InterruptionQuery { status?: string; jobOrderId?: string; page: number; pageSize: number }
