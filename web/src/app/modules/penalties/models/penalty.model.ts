export type PenaltyMethod = "Percent" | "Flat";
export type PenaltyRecurrence = "Once" | "EveryBill";
export interface PenaltyRule { isEnabled: boolean; method: PenaltyMethod; value: number; graceDays: number; recurrence: PenaltyRecurrence; capPercent: number | null }
