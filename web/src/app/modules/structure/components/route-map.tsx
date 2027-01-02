import { useEffect, useRef } from "react";
import { theme } from "antd";
import L from "leaflet";
import { MAP_CLASS, mapLabel, useLeafletMap } from "@/app/modules/map/hooks/use-leaflet-map";
import type { PlacedStop } from "../utils/placed-stops";

interface Props { stops: PlacedStop[]; selectedId: string | null; onSelect: (id: string) => void }

function badge({ place, name }: PlacedStop, color: string, chosen: boolean) {
  const el = document.createElement("div");
  el.textContent = String(place);
  el.setAttribute("role", "img");
  el.setAttribute("aria-label", `${place}. ${name}`);
  Object.assign(el.style, {
    display: "flex", alignItems: "center", justifyContent: "center", height: "100%", boxSizing: "border-box", borderRadius: "999px", fontWeight: "600", fontSize: "12px",
    border: `2px solid ${color}`, background: chosen ? "#ffffff" : color, color: chosen ? color : "#ffffff", boxShadow: "0 0 0 2px #ffffff",
  });
  const size = chosen ? 32 : 24;
  return L.divIcon({ className: "", html: el, iconSize: [size, size] });
}

/** The route as it is arranged now: each consumer's number, joined in walking order. */
export default function RouteMap({ stops, selectedId, onSelect }: Props) {
  const { box, map } = useLeafletMap();
  const { token } = theme.useToken();
  const start = useRef(stops);

  // Once: the order changes, the places don't.
  useEffect(() => { map.current!.fitBounds(L.latLngBounds(start.current.map((s) => s.at)), { padding: [32, 32], maxZoom: 18 }); }, [map]);

  useEffect(() => {
    const drawn = L.layerGroup().addTo(map.current!);
    L.polyline(stops.map((s) => s.at), { color: token.colorPrimary, weight: 3, opacity: 0.7, interactive: false }).addTo(drawn);
    for (const s of stops) {
      const chosen = s.id === selectedId;
      L.marker(s.at, { icon: badge(s, token.colorPrimary, chosen), zIndexOffset: chosen ? 10_000 : 0 })
        .bindTooltip(mapLabel(`${s.place}. ${s.name}`)).on("click", () => onSelect(s.id)).addTo(drawn);
    }
    return () => { drawn.remove(); };
  }, [map, stops, selectedId, onSelect, token.colorPrimary]);

  useEffect(() => {
    const chosen = stops.find((s) => s.id === selectedId);
    if (chosen && !map.current!.getBounds().contains(chosen.at)) map.current!.panTo(chosen.at);
  }, [map, stops, selectedId]);

  return <div ref={box} role="region" aria-label="Map of the route" className={`${MAP_CLASS} h-72 lg:h-[calc(100dvh-6rem)] lg:min-h-80`} />;
}
