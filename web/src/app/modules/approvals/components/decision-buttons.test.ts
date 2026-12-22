import { describe, expect, it } from "vitest";
import type { ApprovalInfo } from "../models/approval.model";
import { declineWord } from "./decision-buttons";

const info = (over: Partial<ApprovalInfo>): ApprovalInfo =>
  ({ step: 1, steps: 1, stepLabel: "Step 1", waitingFor: [], canDecide: false, canDecline: false, isOverride: false, noteRequired: false, ...over });

describe("declineWord", () => {
  it("says Reject to someone who decides the request", () => {
    expect(declineWord(info({ canDecide: true, canDecline: true }))).toBe("Reject");
  });

  it("says Withdraw to the requester, who may decline their own request but not approve it", () => {
    expect(declineWord(info({ canDecide: false, canDecline: true }))).toBe("Withdraw");
  });

  it("says Reject when there is no approval to speak of", () => {
    expect(declineWord(null)).toBe("Reject");
    expect(declineWord(undefined)).toBe("Reject");
  });
});
