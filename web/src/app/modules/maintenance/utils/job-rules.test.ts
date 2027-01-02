import { describe, expect, it } from "vitest";
import type { JobLine, JobOrder } from "../models/maintenance.model";
import { checklistOf, dueOf, isOpen, isPlanning, mayRecordUse, stepOf, toDraft, toLines, totalOf } from "./job-rules";

const job = (extra: Partial<JobOrder>) => ({ status: "Assigned", startedAt: null, doneAt: null, response: "OnTime", repair: "OnTime", responseDueAt: "2026-12-01T02:00:00Z", repairDueAt: "2026-12-02T02:00:00Z", ...extra }) as JobOrder;
const line: JobLine = { id: "l1", kind: "Material", materialId: "m1", workerUserId: null, description: "Elbow", unit: "pc", unitCost: 35.5, planned: 2, used: 3, plannedCost: 71, usedCost: 106.5 };

describe("what a job's status allows", () => {
  it("plans before work starts, and records what was used until the work is checked", () => {
    expect(isPlanning("ForApproval") && isPlanning("Assigned")).toBe(true);
    expect(isPlanning("InProgress")).toBe(false);
    expect(mayRecordUse("OnHold") && mayRecordUse("Done")).toBe(true);
    expect(mayRecordUse("Ready") || mayRecordUse("Closed")).toBe(false);
  });

  it("is open until it is closed, rejected or cancelled", () => {
    expect(isOpen("Done")).toBe(true);
    expect(["Closed", "Rejected", "Cancelled"].some((s) => isOpen(s as never))).toBe(false);
    expect(stepOf("Cancelled")).toBeNull();
    expect(stepOf("OnHold")).toBe(stepOf("InProgress"));
  });
});

describe("the target shown for a job", () => {
  it("is to start, then to finish", () => {
    expect(dueOf(job({}))).toMatchObject({ what: "Start", at: "2026-12-01T02:00:00Z" });
    expect(dueOf(job({ status: "InProgress", startedAt: "2026-12-01T01:00:00Z" }))).toMatchObject({ what: "Finish", at: "2026-12-02T02:00:00Z" });
  });

  it("is to finish when even that has passed before it started", () => {
    expect(dueOf(job({ response: "Late", repair: "Late" }))).toMatchObject({ what: "Finish", timing: "Late" });
  });

  it("is none without a target, or once the work is done", () => {
    expect(dueOf(job({ responseDueAt: null, repairDueAt: null }))).toBeNull();
    expect(dueOf(job({ status: "Done", startedAt: "x", doneAt: "y" }))).toBeNull();
    expect(dueOf(job({ status: "Cancelled" }))).toBeNull();
  });
});

describe("cost lines", () => {
  it("edit the plan, or what was used, and keep the other", () => {
    expect(toLines([toDraft(line, false)], false)).toMatchObject([{ id: "l1", planned: 2, used: 0, unitCost: 35.5 }]);
    expect(toLines([toDraft(line, true)], true)).toMatchObject([{ id: "l1", planned: 2, used: 3 }]);
  });

  it("are not sent while one is unfinished", () => {
    const draft = toDraft(line, false);
    expect(toLines([{ ...draft, quantity: 0 }], false)).toBeNull();
    expect(toLines([{ ...draft, quantity: 0 }], true)).not.toBeNull();
    expect(toLines([{ ...draft, unitCost: null }], false)).toBeNull();
    expect(toLines([{ ...draft, kind: "Other", materialId: null, description: " " }], false)).toBeNull();
  });

  it("add up rounded line by line", () => {
    expect(totalOf([{ unitCost: 0.335, quantity: 1 }, { unitCost: 10, quantity: 1.5 }])).toBe(15.34);
  });
});

it("reads a checklist one line each, without blanks and repeats", () => {
  expect(checklistOf("Close the valve\n\n  Dig \nDig")).toEqual(["Close the valve", "Dig"]);
});
