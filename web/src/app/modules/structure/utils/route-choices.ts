import type { RouteDto } from "../models/structure.model";

/** The routes to switch between: the active ones and the current one, in the order of the structure, under their zones. */
export function routeChoices(routes: RouteDto[], currentId: string) {
  const open = routes.filter((r) => r.isActive || r.id === currentId);
  const at = open.findIndex((r) => r.id === currentId);
  const zones = new Map<string, { label: string; options: { value: string; label: string }[] }>();
  for (const r of open) {
    const zone = zones.get(r.zoneId) ?? { label: `${r.zoneName} · ${r.barangayName}`, options: [] };
    zone.options.push({ value: r.id, label: r.name });
    zones.set(r.zoneId, zone);
  }
  return { groups: [...zones.values()], count: open.length, previous: at > 0 ? open[at - 1] : undefined, next: at >= 0 ? open[at + 1] : undefined };
}
