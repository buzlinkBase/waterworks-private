import type { TransferChargeLine } from "../models/transfer.model";

/** A charge being typed. */
export interface ChargeDraft { description: string; amount: number | null }

const isBlank = (line: ChargeDraft) => !line.description.trim() && !line.amount;

/** The lines to send, or null while one is only half filled in. Blank lines are left out. */
export function finishedLines(drafts: ChargeDraft[]): TransferChargeLine[] | null {
  const lines = drafts.filter((d) => !isBlank(d));
  if (lines.some((d) => !d.description.trim() || !d.amount)) return null;
  return lines.map((d) => ({ description: d.description.trim(), amount: d.amount! }));
}
