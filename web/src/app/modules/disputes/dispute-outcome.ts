import type { Dispute } from "./dispute.api";

export type Outcome = "Correct" | "TooMuch" | "TooLittle" | "Withdrawn";

/** The memo that takes a bill from its charges to the correct amount; not valid when the amount goes the other way. */
export function memoFor(outcome: "TooMuch" | "TooLittle", charges: number, correct: number) {
  const change = Math.round((correct - charges) * 100) / 100;
  return outcome === "TooMuch"
    ? { kind: "Credit" as const, amount: -change, valid: change < 0 }
    : { kind: "Debit" as const, amount: change, valid: change > 0 };
}

/** An open dispute whose memo is still being decided. */
export const isWaiting = (d: Pick<Dispute, "status" | "memo">) =>
  d.status === "Open" && (d.memo?.status === "Pending" || d.memo?.status === "PartlyApproved");
