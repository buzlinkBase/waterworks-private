import { lazy, Suspense, useState } from "react";
import { Form, InputNumber } from "antd";
import { EnvironmentOutlined } from "@ant-design/icons";
import { Button } from "@onepunch/ui/components/button/button";
import type { LatLng } from "../models/map.model";

// Loaded when opened: it brings the map library.
const LocationPicker = lazy(() => import("./location-picker"));

export interface Coordinates { lat: number | null; lng: number | null }
export const NO_COORDINATES: Coordinates = { lat: null, lng: null };
/** Only one of the two is filled in. */
export const isHalf = ({ lat, lng }: Coordinates) => (lat === null) !== (lng === null);

interface Props {
  value: Coordinates;
  onChange: (value: Coordinates) => void;
  /** The route it will be read on: the map opens there. */
  routeId?: string;
  /** The place kept when both are left blank. */
  kept?: LatLng | null;
  /** Where the map opens when there is no place yet. */
  around?: LatLng | null;
}

/** Latitude and longitude, typed or chosen on the map. Two cells of a form's grid, and a row for the button. */
export function LocationFields({ value, onChange, routeId, kept, around }: Props) {
  const [picking, setPicking] = useState(false);
  const { lat, lng } = value;
  const missing = (one: number | null) => (isHalf(value) && one === null ? { validateStatus: "error" as const, help: "Enter both, or neither" } : {});
  return (
    <>
      <Form.Item label="Latitude" {...missing(lat)}>
        <InputNumber className="w-full!" min={-90} max={90} precision={6} placeholder={kept?.[0].toFixed(6)} value={lat} onChange={(v) => onChange({ lat: v, lng })} />
      </Form.Item>
      <Form.Item label="Longitude" {...missing(lng)}>
        <InputNumber className="w-full!" min={-180} max={180} precision={6} placeholder={kept?.[1].toFixed(6)} value={lng} onChange={(v) => onChange({ lat, lng: v })} />
      </Form.Item>
      <div className="col-span-full mb-6 flex flex-wrap items-center gap-3">
        <Button icon={<EnvironmentOutlined />} onClick={() => setPicking(true)}>Choose on the map</Button>
        {kept && lat === null && lng === null && <span className="text-gray-500">Leave blank to keep the location from the request.</span>}
      </div>
      {picking && (
        <Suspense fallback={null}>
          <LocationPicker title="Choose the location" routeId={routeId} around={around} value={lat !== null && lng !== null ? [lat, lng] : (kept ?? null)}
            onClose={() => setPicking(false)} onPick={([newLat, newLng]) => onChange({ lat: newLat, lng: newLng })} />
        </Suspense>
      )}
    </>
  );
}
