import type { NavGroup } from "../navigation";

export interface PalettePage {
  path: string;
  label: string;
  /** The menu group the page sits under, e.g. "1 · Setup". */
  breadcrumb: string;
}

/** Every page in the (already permission-filtered) menu, with its group. */
export function collectPalettePages(groups: NavGroup[]): PalettePage[] {
  return groups.flatMap((group) =>
    group.items.map((item) => ({ path: item.path, label: item.label, breadcrumb: group.flat ? "" : group.label })),
  );
}

/**
 * Pages matching every word of the query, label matches first, then group matches. An empty query returns the
 * first `limit` pages so the palette isn't blank on open.
 */
export function searchPalettePages(pages: PalettePage[], query: string, limit = 8): PalettePage[] {
  const words = query.toLowerCase().split(/\s+/).filter(Boolean);
  if (words.length === 0) return pages.slice(0, limit);

  const scored: { page: PalettePage; score: number }[] = [];
  for (const page of pages) {
    const label = page.label.toLowerCase();
    const haystack = `${label} ${page.breadcrumb.toLowerCase()}`;
    if (!words.every((w) => haystack.includes(w))) continue;
    const labelHits = words.filter((w) => label.includes(w)).length;
    const startsWith = label.startsWith(words[0]) ? 1 : 0;
    scored.push({ page, score: labelHits * 2 + startsWith });
  }
  return scored.sort((a, b) => b.score - a.score).slice(0, limit).map((s) => s.page);
}
