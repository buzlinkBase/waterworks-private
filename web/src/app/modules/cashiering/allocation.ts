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
