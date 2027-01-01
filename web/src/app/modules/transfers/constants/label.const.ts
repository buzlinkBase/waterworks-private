import type { TransferKind, TransferStatus } from "../models/transfer.model";

export const STATUS_LABEL: Record<TransferStatus, string> = {
  ForInspection: "For inspection", ForApproval: "For approval", Approved: "Approved", Completed: "Moved", Rejected: "Rejected", Cancelled: "Cancelled",
};
export const STATUS_COLOR: Record<TransferStatus, string> = {
  ForInspection: "gold", ForApproval: "blue", Approved: "cyan", Completed: "green", Rejected: "red", Cancelled: "default",
};
export const KIND_LABEL: Record<TransferKind, string> = { NewSite: "New address", Relocation: "Same property" };
