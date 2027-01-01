import { describe, expect, it } from "vitest";
import type { Dispute } from "./dispute.api";
import { isWaiting, memoFor } from "./dispute-outcome";

describe("memoFor", () => {
  it("credits the difference when billed too much", () => expect(memoFor("TooMuch", 177, 120)).toEqual({ kind: "Credit", amount: 57, valid: true }));
  it("debits the difference when billed too little", () => expect(memoFor("TooLittle", 177.1, 177.3)).toEqual({ kind: "Debit", amount: 0.2, valid: true }));
  it("refuses the same amount or the other direction", () => {
    expect(memoFor("TooMuch", 177, 177).valid).toBe(false);
    expect(memoFor("TooMuch", 177, 200).valid).toBe(false);
    expect(memoFor("TooLittle", 177, 100).valid).toBe(false);
  });
});

describe("isWaiting", () => {
  const memo = (status: NonNullable<Dispute["memo"]>["status"]) => ({ id: "1", kind: "Credit" as const, amount: 1, status, memoNumber: null, decisionReason: null });
  it("is only an open dispute with an undecided memo", () => {
    expect(isWaiting({ status: "Open", memo: memo("Pending") })).toBe(true);
    expect(isWaiting({ status: "Open", memo: memo("PartlyApproved") })).toBe(true);
    expect(isWaiting({ status: "Open", memo: memo("Rejected") })).toBe(false);
    expect(isWaiting({ status: "Open", memo: null })).toBe(false);
    expect(isWaiting({ status: "Resolved", memo: memo("Approved") })).toBe(false);
  });
});
