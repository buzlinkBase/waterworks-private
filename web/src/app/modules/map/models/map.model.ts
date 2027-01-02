import type { ConsumerState } from "@/app/modules/consumers/models/consumer.model";

export interface MapRoute { id: string; name: string; zoneId: string; zoneName: string; barangayId: string; barangayName: string }
export interface MapClassification { id: string; name: string }
/** Both coordinates are null when the consumer's place is not recorded. */
export interface MapConsumer {
  id: string; accountNo: string; name: string; address: string | null; state: ConsumerState; classificationId: string; routeId: string; sequence: number;
  latitude: number | null; longitude: number | null;
}
/** Consumers come in walking order within their route. Classifications are all there are, used or not. */
export interface ConsumerMap { routes: MapRoute[]; classifications: MapClassification[]; consumers: MapConsumer[] }

export type LatLng = [latitude: number, longitude: number];

export interface MapPoint { consumer: MapConsumer; at: LatLng; color: string }
export interface MapLine { id: string; name: string; color: string; path: LatLng[] }
export interface MapArea { id: string; name: string; color: string; outline: LatLng[] }
/** What is drawn, from the chosen consumers. */
export interface MapShapes { barangays: MapArea[]; zones: MapArea[]; routes: MapLine[]; points: MapPoint[] }

export type MapLayer = keyof MapShapes;
