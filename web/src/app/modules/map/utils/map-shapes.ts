import type { ConsumerMap, LatLng, MapArea, MapClassification, MapConsumer, MapRoute, MapShapes } from "../models/map.model";

/** The smallest outline around the points, without repeating the first. Empty when they are fewer than three or all in one line. */
export function outlineOf(points: LatLng[]): LatLng[] {
  const sorted = [...points].sort((a, b) => a[1] - b[1] || a[0] - b[0]);
  const turn = (o: LatLng, a: LatLng, b: LatLng) => (a[1] - o[1]) * (b[0] - o[0]) - (a[0] - o[0]) * (b[1] - o[1]);
  const half = (list: LatLng[]) => {
    const chain: LatLng[] = [];
    for (const p of list) {
      while (chain.length >= 2 && turn(chain[chain.length - 2], chain[chain.length - 1], p) <= 0) chain.pop();
      chain.push(p);
    }
    return chain.slice(0, -1);
  };
  const outline = [...half(sorted), ...half(sorted.reverse())];
  return outline.length < 3 ? [] : outline;
}

export const isPlaced = (c: MapConsumer): c is MapConsumer & { latitude: number; longitude: number } => c.latitude !== null && c.longitude !== null;

export interface Neighbor { name: string; at: LatLng }
export interface Neighbors { sameRoute: Neighbor[]; others: Neighbor[] }

/** Who is already placed on the consumer's route, and elsewhere. */
export function neighborsOf(map: ConsumerMap | undefined, routeId?: string, consumerId?: string): Neighbors {
  const found: Neighbors = { sameRoute: [], others: [] };
  for (const c of map?.consumers ?? [])
    if (isPlaced(c) && c.id !== consumerId) (c.routeId === routeId ? found.sameRoute : found.others).push({ name: c.name, at: [c.latitude, c.longitude] });
  return found;
}

export interface PlaceFilter { barangayId?: string; zoneId?: string; routeId?: string }

/** The routes and consumers inside the chosen barangay, zone or route. */
export function within(map: ConsumerMap, { barangayId, zoneId, routeId }: PlaceFilter): ConsumerMap {
  const routes = map.routes.filter((r) => (!barangayId || r.barangayId === barangayId) && (!zoneId || r.zoneId === zoneId) && (!routeId || r.id === routeId));
  const ids = new Set(routes.map((r) => r.id));
  return { ...map, routes, consumers: map.consumers.filter((c) => ids.has(c.routeId)) };
}

/** One color per zone, in the order of the structure. They repeat when there are more zones than colors, so zones are also named on the map. */
export function zoneColors(routes: MapRoute[], palette: readonly string[]): Map<string, string> {
  const colors = new Map<string, string>();
  for (const r of routes) if (!colors.has(r.zoneId)) colors.set(r.zoneId, palette[colors.size % palette.length]);
  return colors;
}

/** One color per classification, in the order of the setup. Those after the last color share the rest color: a repeated color would name the wrong one. */
export const classificationColors = (classifications: MapClassification[], palette: readonly string[], rest: string): Map<string, string> =>
  new Map(classifications.map((c, i) => [c.id, palette[i] ?? rest]));

/** Barangays and zones are outlined around their consumers, and a route joins its consumers in walking order. Consumers wear the color of their classification. */
export function shapesOf({ routes, consumers }: ConsumerMap, colors: Map<string, string>, classColors: Map<string, string>, barangayColor: string): MapShapes {
  const routeById = new Map(routes.map((r) => [r.id, r]));
  const paths = new Map<string, LatLng[]>();
  const shapes: MapShapes = { barangays: [], zones: [], routes: [], points: [] };
  for (const c of consumers) {
    const route = routeById.get(c.routeId);
    if (!route || !isPlaced(c)) continue;
    const at: LatLng = [c.latitude, c.longitude];
    const path = paths.get(route.id);
    if (path) path.push(at); else paths.set(route.id, [at]);
    shapes.points.push({ consumer: c, at, color: classColors.get(c.classificationId) ?? barangayColor });
  }

  const areas = (idOf: (r: MapRoute) => string, nameOf: (r: MapRoute) => string, colorOf: (r: MapRoute) => string): MapArea[] =>
    [...new Map(routes.map((r) => [idOf(r), r])).entries()]
      .map(([id, r]) => ({ id, name: nameOf(r), color: colorOf(r), outline: outlineOf(routes.filter((x) => idOf(x) === id).flatMap((x) => paths.get(x.id) ?? [])) }))
      .filter((a) => a.outline.length > 0);

  shapes.barangays = areas((r) => r.barangayId, (r) => r.barangayName, () => barangayColor);
  shapes.zones = areas((r) => r.zoneId, (r) => r.zoneName, (r) => colors.get(r.zoneId) ?? barangayColor);
  shapes.routes = routes.map((r) => ({ id: r.id, name: r.name, color: colors.get(r.zoneId) ?? barangayColor, path: paths.get(r.id) ?? [] })).filter((r) => r.path.length > 1);
  return shapes;
}
