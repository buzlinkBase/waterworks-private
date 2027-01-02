import type { JobLine, JobLineRequest, JobOrder, JobStatus, LineKind, Timeliness } from "../models/maintenance.model";

const PLANNING: JobStatus[] = ["ForApproval", "Ready", "Assigned"];
const WORKING: JobStatus[] = ["InProgress", "OnHold"];

/** Work hasn't started: the job itself and its estimate can still change. */
export const isPlanning = (s: JobStatus) => PLANNING.includes(s);
/** The crew is on it: the checklist is ticked and what was used is recorded. */
export const isWorking = (s: JobStatus) => WORKING.includes(s);
export const isOpen = (s: JobStatus) => isPlanning(s) || isWorking(s) || s === "Done";
/** What was used may still be put right until the work is checked. */
export const mayRecordUse = (s: JobStatus) => isWorking(s) || s === "Done";

/** Where a job is on its way, for the steps on its page. A rejected or cancelled one left it. */
export const stepOf = (s: JobStatus): number | null => ({ ForApproval: 0, Ready: 1, Assigned: 2, InProgress: 3, OnHold: 3, Done: 4, Closed: 5, Rejected: null, Cancelled: null })[s];

/** The one target that counts now: to start, and once started to finish. */
export function dueOf(j: Pick<JobOrder, "startedAt" | "doneAt" | "status" | "response" | "repair" | "responseDueAt" | "repairDueAt">): { at: string; timing: Timeliness; what: "Start" | "Finish" } | null {
  if (!isOpen(j.status) || j.doneAt) return null;
  // Not started and already past the time to finish: that is the worse one.
  if (!j.startedAt && j.responseDueAt && j.repair !== "Late") return { at: j.responseDueAt, timing: j.response, what: "Start" };
  return j.repairDueAt ? { at: j.repairDueAt, timing: j.repair, what: "Finish" } : null;
}

// ── Cost lines ───────────────────────────────────────────────────────────────────────────────────

/** A cost line being edited. `key` also tells new lines apart. */
export interface LineDraft { key: string; id: string | null; kind: LineKind; materialId: string | null; workerUserId: string | null; description: string; unit: string; unitCost: number | null; planned: number; quantity: number | null }

/** `used`: what the crew used is edited, otherwise the plan. */
export const toDraft = (l: JobLine, used: boolean): LineDraft => ({ key: l.id, id: l.id, kind: l.kind, materialId: l.materialId, workerUserId: l.workerUserId, description: l.description, unit: l.unit, unitCost: l.unitCost, planned: l.planned, quantity: used ? l.used : l.planned });

/** Rounded per line as the API does, so the total is what the lines add up to. */
export const lineCost = (unitCost: number | null, quantity: number | null) => Math.round(((unitCost ?? 0) * (quantity ?? 0) + Number.EPSILON) * 100) / 100;
export const totalOf = (lines: Pick<LineDraft, "unitCost" | "quantity">[]) => Math.round(lines.reduce((sum, l) => sum + lineCost(l.unitCost, l.quantity), 0) * 100) / 100;

/** Ready to send, or null while one of them isn't filled in. A planned line needs a quantity; a used one may be 0. */
export function toLines(drafts: LineDraft[], used: boolean): JobLineRequest[] | null {
  const ok = drafts.every((d) => (d.kind === "Material" && d.materialId !== null || d.description.trim() !== "") && d.unitCost !== null && d.quantity !== null && (used ? d.quantity >= 0 : d.quantity > 0));
  return ok ? drafts.map((d) => ({
    id: d.id, kind: d.kind, materialId: d.materialId, workerUserId: d.workerUserId, description: d.description.trim() || null, unit: d.unit.trim() || null, unitCost: d.unitCost,
    planned: used ? d.planned : d.quantity!, used: used ? d.quantity! : 0,
  })) : null;
}

/** A checklist typed one line each. */
export const checklistOf = (text: string) => [...new Set(text.split("\n").map((l) => l.trim()).filter(Boolean))];
