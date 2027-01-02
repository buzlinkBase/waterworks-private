import type { LedgerKind } from "../models/consumer.model";

export const STATE_COLOR: Record<string, string> = {
  Active: "green",
  Disconnected: "orange",
  Closed: "default",
  Applicant: "blue",
};

export const STATE_OPTIONS = [
  { value: "Active", label: "Active" },
  { value: "Disconnected", label: "Disconnected" },
  { value: "Closed", label: "Closed" },
  { value: "Applicant", label: "Applicant" },
];

export const LEDGER_KIND_LABEL: Record<LedgerKind, string> = {
  Opening: "Opening", Bill: "Bill", Payment: "Payment", Penalty: "Penalty", Adjustment: "Adjustment", Reversal: "Reversal", Fee: "Fee", EarlyPayment: "Early payment",
};
export const LEDGER_KIND_OPTIONS = (Object.keys(LEDGER_KIND_LABEL) as LedgerKind[]).map((value) => ({ value, label: LEDGER_KIND_LABEL[value] }));
