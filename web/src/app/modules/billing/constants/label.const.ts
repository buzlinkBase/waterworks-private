import type { BillRunScope, RunStatus } from "../models/billing.model";

export const STATUS_COLOR: Record<RunStatus, string> = { Draft: "blue", Posted: "green", Released: "default", "No bills": "default" };

export const SCOPE_LABEL: Record<BillRunScope, string> = { Location: "Whole location", Barangay: "Barangay", Zone: "Zone", Route: "Route" };

/** The reasons a consumer could not be billed, as the API names them. */
export const EXCEPTION_LABEL: Record<string, string> = {
  NoReading: "No reading",
  ReadingNotApproved: "Not approved yet",
  NotRead: "Not read",
  ReadingRejected: "Rejected",
  NoMeter: "No meter",
  NoSchedule: "No schedule",
  NoRate: "No rate",
  NotMade: "Bill not made",
};

export const WARNING_COLOR: Record<string, string> = { "No use": "orange", "High use": "volcano", "Earlier months": "purple", "Credit balance": "blue", "Discount ends soon": "gold", "Has penalty": "red" };
