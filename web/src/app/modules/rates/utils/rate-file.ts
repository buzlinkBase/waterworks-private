import type { ImportRow } from "@/app/modules/import/models/import.model";
import type { RateFormValues } from "./rate-form";

type PriceList = RateFormValues["lists"][number];

/** The rows of a rates file as the form's price lists: one per classification and meter size, tiers in order. */
export function rateListsFromRows(rows: ImportRow[], classifications: { id: string; name: string; code: string }[]): { lists: PriceList[]; errors: string[] } {
  const errors: string[] = [];
  const groups = new Map<string, PriceList & { label: string }>();

  for (const { row, cells } of rows) {
    const wanted = cells.Classification?.toLowerCase();
    const classification = classifications.find((c) => c.name.toLowerCase() === wanted) ?? classifications.find((c) => c.code.toLowerCase() === wanted);
    const number = (field: string, whenBlank: number | null): number | null => {
      const text = cells[field];
      if (!text) return whenBlank;
      const value = Number(text.replaceAll(",", ""));
      if (Number.isFinite(value)) return value;
      errors.push(`Line ${row}: ${field} '${text}' is not a number.`);
      return null;
    };
    if (!classification) {
      errors.push(cells.Classification ? `Line ${row}: there is no active classification '${cells.Classification}'.` : `Line ${row}: Classification is required.`);
      continue;
    }
    if (!cells.Rate) errors.push(`Line ${row}: Rate is required.`);
    const tier = { upTo: number("Up to", null), rate: number("Rate", 0) ?? 0, fixedAmount: number("Fixed amount", 0) ?? 0 };
    const meterSize = cells["Meter size"] || null;
    const key = `${classification.id}|${meterSize?.toLowerCase() ?? ""}`;
    const list = groups.get(key) ?? { classificationId: classification.id, meterSize, tiers: [], label: meterSize ? `${classification.name} ${meterSize}` : classification.name };
    list.tiers.push(tier);
    groups.set(key, list);
  }

  const lists = [...groups.values()].map(({ label, ...list }) => {
    const tiers = list.tiers.toSorted((a, b) => (a.upTo ?? Infinity) - (b.upTo ?? Infinity));
    // Checked only when every cell could be read: an unreadable "Up to" would look blank.
    if (errors.length === 0) {
      const open = tiers.filter((t) => t.upTo === null).length;
      if (open !== 1) errors.push(`${label}: leave Up to blank on one line only, the last tier.`);
      if (tiers.some((t, i) => i > 0 && t.upTo !== null && t.upTo === tiers[i - 1].upTo)) errors.push(`${label}: two lines have the same Up to.`);
    }
    return { ...list, tiers };
  });
  return { lists, errors };
}
