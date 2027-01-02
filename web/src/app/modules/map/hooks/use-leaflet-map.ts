import { useEffect, useRef } from "react";
import L from "leaflet";
import "leaflet/dist/leaflet.css";

/** For the box of a map. isolate: Leaflet's layers go up to z-index 1000 and would cover menus and dialogs. */
export const MAP_CLASS = "isolate w-full rounded-lg dark:[&_.leaflet-tile-pane]:[filter:invert(1)_hue-rotate(180deg)_brightness(0.9)]";

/** An OpenStreetMap map in a box. `map` is set before the effects of the component that uses it run. */
export function useLeafletMap() {
  const box = useRef<HTMLDivElement>(null);
  const map = useRef<L.Map | null>(null);

  useEffect(() => {
    const created = L.map(box.current!, { preferCanvas: true }); // one canvas: thousands of dots stay quick
    L.tileLayer("https://tile.openstreetmap.org/{z}/{x}/{y}.png", {
      maxZoom: 19, attribution: '&copy; <a href="https://www.openstreetmap.org/copyright" target="_blank" rel="noreferrer">OpenStreetMap</a> contributors',
    }).addTo(created);
    map.current = created;
    // The side menu opens and closes, which changes the width without a window resize.
    const watch = new ResizeObserver(() => created.invalidateSize());
    watch.observe(box.current!);
    return () => { watch.disconnect(); created.remove(); map.current = null; };
  }, []);

  return { box, map };
}

/** Leaflet reads a text label as HTML, and these are names people typed: hand it an element instead. */
export function mapLabel(text: string) {
  const el = document.createElement("span");
  el.textContent = text;
  return el;
}
