import { useEffect, useRef, useState } from "react";
import { Alert, Modal, Spin, theme, type ModalProps } from "antd";
import L from "leaflet";
import { authStorage } from "@onepunch/core/auth/auth-storage";
import { useConsumerMap } from "../hooks/use-consumer-map";
import { MAP_CLASS, mapLabel, useLeafletMap } from "../hooks/use-leaflet-map";
import type { LatLng } from "../models/map.model";
import { neighborsOf, type Neighbors } from "../utils/map-shapes";
import type { Place } from "../utils/place-search";
import { PlaceSearch } from "./place-search";

interface Props {
  title: string;
  /** Where it is now, if known. */
  value: LatLng | null;
  /** The consumer's route: the map opens there and shows who is already placed on it. */
  routeId?: string;
  /** Left out of the neighbors. */
  consumerId?: string;
  /** Where the map opens when there is no value. Without it: the route, then the other consumers. */
  around?: LatLng | null;
  okText?: string;
  onClose: () => void;
  /** The dialog stays open until this is done, and when it fails. */
  onPick: (at: LatLng) => Promise<unknown> | void;
}

// The whole window: the map takes what the title, search and buttons leave.
const FULL_SCREEN: ModalProps["styles"] = {
  container: { display: "flex", flexDirection: "column", height: "100dvh", borderRadius: 0 },
  body: { display: "flex", flexDirection: "column", gap: 12, flex: 1, minHeight: 0 },
};

/** Sets a location by clicking on the map. Mount it only while it is open. */
export default function LocationPicker({ title, value, routeId, consumerId, around, okText = "Use this location", onClose, onPick }: Props) {
  // Someone who inspects may not be allowed to see consumers: the map then opens without them.
  const { data, isLoading } = useConsumerMap(authStorage.hasPermission("waterworks:Consumer:View"));
  const [at, setAt] = useState(value);
  const [saving, setSaving] = useState(false);

  const save = async () => {
    setSaving(true);
    try { await onPick(at!); onClose(); } catch { /* the request already said what went wrong */ } finally { setSaving(false); }
  };

  return (
    <Modal open title={title} width="100vw" style={{ top: 0, maxWidth: "100vw", margin: 0, padding: 0 }} styles={FULL_SCREEN} okText={okText} okButtonProps={{ disabled: !at, loading: saving }} onOk={() => void save()} onCancel={onClose}>
      <Alert type="info" showIcon message={at ? `${at[0].toFixed(6)}, ${at[1].toFixed(6)}. Click somewhere else to move it.` : "Search for the place or zoom in, then click where the meter goes."} />
      {isLoading ? <div className="flex flex-1 items-center justify-center"><Spin /></div>
        : <PickerMap at={at} onChange={setAt} around={around} neighbors={neighborsOf(data, routeId, consumerId)} />}
    </Modal>
  );
}

const PHILIPPINES: LatLng = [12.3, 122.6];

function PickerMap({ at, onChange, around, neighbors }: { at: LatLng | null; onChange: (at: LatLng) => void; around?: LatLng | null; neighbors: Neighbors }) {
  const { box, map } = useLeafletMap();
  const { token } = theme.useToken();
  const start = useRef({ from: at ?? around, neighbors });

  useEffect(() => {
    const m = map.current!;
    const { from, neighbors: { sameRoute, others } } = start.current;
    const nearest = sameRoute.length > 0 ? sameRoute : others;
    if (from) m.setView(from, 18);
    else if (nearest.length > 0) m.fitBounds(L.latLngBounds(nearest.map((n) => n.at)), { padding: [32, 32], maxZoom: 18 });
    else m.setView(PHILIPPINES, 6);
    for (const n of sameRoute)
      L.circleMarker(n.at, { radius: 5, weight: 2, color: "#ffffff", fillColor: "#6b7280", fillOpacity: 1 }).bindTooltip(mapLabel(n.name)).addTo(m);
  }, [map]);

  useEffect(() => {
    const m = map.current!;
    const pick = (e: L.LeafletMouseEvent) => {
      const { lat, lng } = e.latlng.wrap();
      onChange([Number(lat.toFixed(6)), Number(lng.toFixed(6))]);
    };
    m.on("click", pick);
    return () => { m.off("click", pick); };
  }, [map, onChange]);

  useEffect(() => {
    if (!at) return;
    const marker = L.circleMarker(at, { radius: 10, weight: 4, color: "#ffffff", fillColor: token.colorError, fillOpacity: 1, interactive: false }).addTo(map.current!);
    return () => { marker.remove(); };
  }, [map, at, token.colorError]);

  // Only moves the map: a found place is a street or an area, so the exact spot is still clicked.
  const show = (place: Place) => {
    if (place.bounds) map.current!.fitBounds(place.bounds, { maxZoom: 18 });
    else map.current!.setView(place.at, 18);
  };

  return (
    <>
      <PlaceSearch viewbox={() => map.current!.getBounds().toBBoxString()} onFound={show} />
      <div ref={box} role="region" aria-label="Click to set the location" className={`${MAP_CLASS} min-h-0 flex-1 cursor-crosshair!`} />
    </>
  );
}
