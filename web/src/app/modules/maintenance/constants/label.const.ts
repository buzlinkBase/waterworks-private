import type { AssetCondition, AssetKind, HoldReason, InterruptionStatus, IntervalUnit, JobKind, JobStatus, LineKind, Priority, RequestSource, RequestStatus } from "../models/maintenance.model";

export const PRIORITIES: Priority[] = ["Emergency", "High", "Normal", "Low"];
export const PRIORITY_COLOR: Record<Priority, string> = { Emergency: "red", High: "orange", Normal: "blue", Low: "default" };

export const SOURCE_LABEL: Record<RequestSource, string> = { Phone: "Phone call", WalkIn: "At the office", TextMessage: "Text message", SocialMedia: "Social media", FieldStaff: "Field staff", Reading: "Meter reading" };

export const REQUEST_STATUS_LABEL: Record<RequestStatus, string> = { Open: "New", InProgress: "Job order out", Resolved: "Resolved", Duplicate: "Duplicate", NoAction: "No action" };
export const REQUEST_STATUS_COLOR: Record<RequestStatus, string> = { Open: "gold", InProgress: "blue", Resolved: "green", Duplicate: "default", NoAction: "default" };

export const JOB_KIND_LABEL: Record<JobKind, string> = { Corrective: "Repair", Preventive: "Scheduled care", Inspection: "Inspection" };
export const JOB_STATUS_LABEL: Record<JobStatus, string> = {
  ForApproval: "For approval", Ready: "Ready", Assigned: "Assigned", InProgress: "In progress", OnHold: "On hold", Done: "To be checked", Closed: "Closed", Rejected: "Rejected", Cancelled: "Cancelled",
};
export const JOB_STATUS_COLOR: Record<JobStatus, string> = {
  ForApproval: "purple", Ready: "gold", Assigned: "cyan", InProgress: "blue", OnHold: "orange", Done: "geekblue", Closed: "green", Rejected: "red", Cancelled: "default",
};
/** The unfinished ones, in the order a job goes through them. Also the columns of the board. */
export const OPEN_JOB_STATUSES: JobStatus[] = ["ForApproval", "Ready", "Assigned", "InProgress", "OnHold", "Done"];

export const HOLD_LABEL: Record<HoldReason, string> = { Materials: "Waiting for materials", Weather: "Bad weather", NoAccess: "No access", Permit: "Waiting for a permit", Other: "Other" };
export const LINE_LABEL: Record<LineKind, string> = { Material: "Material", Labor: "Labor", Other: "Other cost" };

export const ASSET_KIND_LABEL: Record<AssetKind, string> = { Source: "Water source", Pump: "Pump", Tank: "Tank", Valve: "Valve", Hydrant: "Hydrant", Main: "Main line", Treatment: "Treatment", Other: "Other" };
export const CONDITION_LABEL: Record<AssetCondition, string> = { Good: "Good", Fair: "Fair", Poor: "Poor", OutOfService: "Out of service" };
export const CONDITION_COLOR: Record<AssetCondition, string> = { Good: "green", Fair: "gold", Poor: "orange", OutOfService: "red" };

export const UNIT_LABEL: Record<IntervalUnit, string> = { Days: "days", Weeks: "weeks", Months: "months" };
export const INTERRUPTION_COLOR: Record<InterruptionStatus, string> = { Scheduled: "blue", Ongoing: "red", Restored: "green", Cancelled: "default" };

/** The choices of a select, from a list of labels. */
export const choices = <K extends string>(labels: Record<K, string>) => (Object.keys(labels) as K[]).map((value) => ({ value, label: labels[value] }));
