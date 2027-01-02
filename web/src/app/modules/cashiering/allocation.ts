import type { OpenItem } from "./models/cashiering.model";

export interface Share { item: OpenItem; amount: number }

/** What a payment would settle, oldest first, and what is left over as advance credit (the API does the real thing). */
export function previewAllocation(items: OpenItem[], amount: number): { shares: Share[]; advance: number } {
  let left = Math.round(amount * 100);
  const shares: Share[] = [];
  for (const item of items) {
    if (left <= 0) break;
    const take = Math.min(left, Math.round(item.open * 100));
    if (take > 0) shares.push({ item, amount: take / 100 });
    left -= take;
  }
  return { shares, advance: left / 100 };
}

/** What the oldest `count` items add up to: the amount that pays exactly those. */
export const amountThrough = (items: OpenItem[], count: number): number =>
  items.slice(0, count).reduce((sum, i) => sum + Math.round(i.open * 100), 0) / 100;

export type Coverage = "full" | "part" | "none";

/** How much of each item an amount pays, in the order of the items. */
export function coverage(items: OpenItem[], amount: number): Coverage[] {
  const paid = new Map(previewAllocation(items, amount).shares.map((s) => [s.item.ledgerEntryId, s.amount]));
  return items.map((i) => {
    const share = paid.get(i.ledgerEntryId);
    return share === undefined ? "none" : Math.round(share * 100) === Math.round(i.open * 100) ? "full" : "part";
  });
}


export interface PenaltyLeft { amount: number; earlyDiscount: number; earlyUntil: string | null }

/**
 * When a payment leaves nothing open but penalties: how much, and the discount their bills then don't earn. A bill it pays
 * in full and in time earns its own discount at once, and that credit goes to what is still open, so it counts here.
 */
export function penaltyLeft(items: OpenItem[], amount: number): PenaltyLeft | null {
  if (amount <= 0) return null;
  const covered = coverage(items, amount);
  const open = items.filter((_, i) => covered[i] !== "full");
  if (open.length === 0 || open.some((i) => !i.isPenalty)) return null;

  const unpaidBills = new Set(open.map((i) => i.billId));
  const discounts = new Map(items.filter((i) => i.billId).map((i) => [i.billId, i]));
  let credit = 0, lost = 0;
  let until: string | null = null;
  for (const [billId, i] of discounts) {
    if (!unpaidBills.has(billId)) { credit += Math.round(i.earlyDiscount * 100); continue; }
    lost += Math.round(i.earlyDiscount * 100);
    if (i.earlyUntil && (until === null || i.earlyUntil < until)) until = i.earlyUntil;
  }
  const left = items.reduce((sum, i) => sum + Math.round(i.open * 100), 0) - Math.round(amount * 100) - credit;
  return left > 0 ? { amount: left / 100, earlyDiscount: lost / 100, earlyUntil: until } : null;
}
