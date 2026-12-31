import { describe, expect, it } from "vitest";
import type { Order } from "../models/disconnection.model";
import { orderSteps } from "./order-steps";

const order = (o: Partial<Order>): Order => ({
  id: "1", orderNumber: "WO-000001", consumerId: "c", accountNo: "000001", consumerName: "Ana", address: null, status: "Pending", reason: "Unpaid bills", reasonKind: "UnpaidBills",
  amountDue: 378, overdueBills: 1, notes: null, requestedBy: "Clerk", requestedAt: "2026-12-18", isMine: true, approval: null, decidedBy: null, decidedAt: null, decisionReason: null,
  disconnectedOn: null, disconnectedBy: null, finalReading: null, reconnectionFee: 0, reconnectedOn: null, reconnectedBy: null, balance: 378, consumerState: "Active", overdueNow: 378,
  unreadableReason: null, finalUsage: 0, finalCharge: 0, finalChargeDetail: null, reconnectionRequestedBy: null, reconnectionRequestedAt: null, visits: [], appliedBy: null, wantedOn: null, ...o,
});
const now = (o: Partial<Order>) => orderSteps(order(o), "PHP").find((s) => s.status === "process")?.key;

describe("the steps of a work order", () => {
  it("points at the one thing to do next", () => {
    expect(now({ status: "Pending" })).toBe("approved");
    expect(now({ status: "Approved" })).toBe("cut");
    expect(now({ status: "Disconnected" })).toBe("asked");
    expect(now({ status: "Reconnecting", balance: 100 })).toBe("paid");
    expect(now({ status: "Reconnecting", balance: 0 })).toBe("back");
    expect(now({ status: "Reconnected", balance: 0 })).toBeUndefined();
  });

  it("stops at a rejection and says why", () => {
    const steps = orderSteps(order({ status: "Rejected", decidedBy: "Manager", decidedAt: "2026-12-18", decisionReason: "Promised to pay" }), "PHP");
    expect(steps.map((s) => s.key)).toEqual(["made", "ended"]);
    expect(steps[1].lines).toContain("Promised to pay");
  });

  it("starts at the reconnection for a consumer cut before Water Works", () => {
    expect(orderSteps(order({ status: "Reconnecting", reasonKind: "AlreadyDisconnected" }), "PHP").map((s) => s.key)).toEqual(["asked", "paid", "back"]);
  });

  it("tells the crew not to cut someone who paid, and keeps failed visits", () => {
    const cut = orderSteps(order({ status: "Approved", overdueNow: 0, visits: [{ id: "v", on: "2026-12-17", result: "NobodyHome", note: "Gate locked", recordedBy: "Crew" }] }), "PHP").find((s) => s.key === "cut")!;
    expect(cut.lines[0]).toContain("Nobody home, Gate locked");
    expect(cut.lines[1]).toContain("the service stays on");
  });
});
