import { useEffect, useRef } from "react";
import L from "leaflet";
import { MAP_CLASS, mapLabel, useLeafletMap } from "../hooks/use-leaflet-map";
import type { MapLayer, MapShapes } from "../models/map.model";

interface Props {
  shapes: MapShapes;
  /** The map moves to fit the shapes when this changes. */
  fitKey: string;
  layers: MapLayer[]; selectedId: string | null; onSelect: (id: string) => void;
}

/** Draws the shapes on OpenStreetMap. It stays put when a layer is switched or a consumer is chosen or moved, unless that consumer is out of view. */
export function ConsumerMapView({ shapes, fitKey, layers, selectedId, onSelect }: Props) {
  const { box, map } = useLeafletMap();
  const now = useRef(shapes);
  now.current = shapes;

  useEffect(() => {
    const { points } = now.current;
    if (points.length > 0) map.current?.fitBounds(L.latLngBounds(points.map((p) => p.at)), { padding: [32, 32], maxZoom: 17 });
  }, [map, fitKey]);

  useEffect(() => {
    const chosen = shapes.points.find((p) => p.consumer.id === selectedId);
    if (chosen && map.current && !map.current.getBounds().contains(chosen.at)) map.current.panTo(chosen.at);
  }, [map, shapes, selectedId]);

  useEffect(() => {
    if (!map.current) return;
    const drawn = L.layerGroup().addTo(map.current);
    // Largest first: later ones lie on top and take the click.
    if (layers.includes("barangays")) for (const a of shapes.barangays)
      L.polygon(a.outline, { color: a.color, weight: 2, dashArray: "6 6", fill: false, interactive: false })
        .bindTooltip(mapLabel(a.name), { permanent: true, direction: "top" }).addTo(drawn);
    if (layers.includes("zones")) for (const a of shapes.zones)
      L.polygon(a.outline, { color: a.color, weight: 1, fillOpacity: 0.15, interactive: false })
        .bindTooltip(mapLabel(a.name), { permanent: true, direction: "center" }).addTo(drawn);
    if (layers.includes("routes")) for (const r of shapes.routes)
      L.polyline(r.path, { color: r.color, weight: 3, opacity: 0.8 }).bindTooltip(mapLabel(r.name), { sticky: true }).addTo(drawn);
    if (layers.includes("points")) for (const p of shapes.points) {
      const chosen = p.consumer.id === selectedId;
      const active = p.consumer.state === "Active";
      // Hollow: not connected now, or not yet.
      L.circleMarker(p.at, { radius: chosen ? 10 : 6, weight: chosen ? 4 : 2, color: active && !chosen ? "#ffffff" : p.color, fillColor: active ? p.color : "#ffffff", fillOpacity: 1 })
        .bindTooltip(mapLabel(`${p.consumer.name} · ${p.consumer.accountNo}`)).on("click", () => onSelect(p.consumer.id)).addTo(drawn);
    }
    return () => { drawn.remove(); };
  }, [map, shapes, layers, selectedId, onSelect]);

  return <div ref={box} role="region" aria-label="Map of the consumers" className={`${MAP_CLASS} h-[60vh] min-h-80`} />;
}
