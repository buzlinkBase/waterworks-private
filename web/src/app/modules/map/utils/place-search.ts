import type { LatLng } from "../models/map.model";

/** A place the search found. `bounds` is its south-west and north-east corners. */
export interface Place { id: string; name: string; at: LatLng; bounds: [LatLng, LatLng] | null }

/** "10.3157, 123.8854" typed or pasted from another map. Null when it isn't a latitude and longitude. */
export function parseCoordinates(text: string): LatLng | null {
  const match = /^\s*(-?\d{1,2}(?:\.\d+)?)\s*[,\s]\s*(-?\d{1,3}(?:\.\d+)?)\s*$/.exec(text);
  if (!match) return null;
  const [lat, lng] = [Number(match[1]), Number(match[2])];
  return Math.abs(lat) <= 90 && Math.abs(lng) <= 180 ? [lat, lng] : null;
}

interface NominatimPlace { place_id: number; display_name: string; lat: string; lon: string; boundingbox?: string[] }

/** Numbers come as text, and the box as south, north, west, east. */
export function toPlace(p: NominatimPlace): Place {
  const box = p.boundingbox?.map(Number);
  return {
    id: String(p.place_id), name: p.display_name, at: [Number(p.lat), Number(p.lon)],
    bounds: box?.length === 4 && box.every(Number.isFinite) ? [[box[0], box[2]], [box[1], box[3]]] : null,
  };
}
