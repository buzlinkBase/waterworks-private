import { toPlace, type Place } from "../utils/place-search";

const ENDPOINT = "https://nominatim.openstreetmap.org/search";

/**
 * Finds a place in the Philippines by name, nearest to what the map shows first. OpenStreetMap's public search: call it
 * only when someone asks (its rules forbid searching on every key). Plain fetch, so our sign-in is never sent to it.
 * @param viewbox west, south, east, north
 */
export async function searchPlaces(text: string, viewbox: string, signal: AbortSignal): Promise<Place[]> {
  const query = new URLSearchParams({ format: "jsonv2", limit: "6", countrycodes: "ph", "accept-language": "en", viewbox, q: text });
  const response = await fetch(`${ENDPOINT}?${query}`, { signal });
  if (!response.ok) throw new Error(`The place search answered ${response.status}.`);
  return ((await response.json()) as Parameters<typeof toPlace>[0][]).map(toPlace);
}
