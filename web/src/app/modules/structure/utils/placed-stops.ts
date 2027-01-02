import type { RouteStop } from "../models/structure.model";

/** `place` is its number in the list, counted over everyone. */
export interface PlacedStop { id: string; name: string; place: number; at: [latitude: number, longitude: number] }

/** The consumers that have a location, in the order of the list. */
export function placedStops(ids: string[], byId: Map<string, RouteStop>): PlacedStop[] {
  return ids.flatMap((id, i) => {
    const s = byId.get(id);
    return s && s.latitude != null && s.longitude != null ? [{ id, name: s.name, place: i + 1, at: [s.latitude, s.longitude] as [number, number] }] : [];
  });
}
