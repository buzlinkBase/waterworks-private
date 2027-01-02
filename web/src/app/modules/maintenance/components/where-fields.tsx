import { Form, Input, Select } from "antd";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { ConsumerSelect } from "@/app/modules/consumers/components/consumer-select";
import { useConsumer } from "@/app/modules/consumers/hooks/use-consumer-queries";
import { isHalf, LocationFields, NO_COORDINATES, type Coordinates } from "@/app/modules/map/components/location-fields";
import { AddZone } from "@/app/modules/structure/components/add-config";
import { WithAdd } from "@/shared/components/with-add";
import { useAssetChoices, useZoneChoices } from "../hooks/use-choices";
import { useAssets } from "../hooks/use-maintenance-queries";
import type { PlaceRequest } from "../models/maintenance.model";
import { AddAsset } from "./add-maintenance";

export interface Where { consumerId: string | null; assetId: string | null; zoneId: string | null; address: string; at: Coordinates }
export const NOWHERE: Where = { consumerId: null, assetId: null, zoneId: null, address: "", at: NO_COORDINATES };

export const whereOf = (r: PlaceRequest): Where => ({ consumerId: r.consumerId, assetId: r.assetId, zoneId: r.zoneId, address: r.address ?? "", at: { lat: r.latitude, lng: r.longitude } });
export const toPlace = (w: Where): PlaceRequest => ({ consumerId: w.consumerId, assetId: w.assetId, zoneId: w.zoneId, address: w.address.trim() || null, latitude: w.at.lat, longitude: w.at.lng });
/** At least one way to find it, and no half-typed pin. */
export const isSomewhere = (w: Where) => (!!w.consumerId || !!w.assetId || !!w.address.trim() || w.at.lat !== null) && !isHalf(w.at);

interface Props { value: Where; onChange: (value: Where) => void; /** Shown for a consumer chosen before. */ consumerLabel?: string }

/** Where the problem is: a consumer, an asset, an address or a pin. Any one is enough; the rest comes from the consumer or the asset. */
export function WhereFields({ value, onChange, consumerLabel }: Props) {
  const mayFindConsumers = useHasPermission("waterworks:Consumer:View");
  const zones = useZoneChoices();
  const assetChoices = useAssetChoices(value.assetId);
  const asset = useAssets({ all: true }).data?.find((a) => a.id === value.assetId);
  const { data: consumer } = useConsumer(mayFindConsumers ? (value.consumerId ?? undefined) : undefined);
  const set = (part: Partial<Where>) => onChange({ ...value, ...part });
  // The same order as the API: the asset's own place, then the consumer's.
  const known = [asset, consumer].find((x) => x && x.latitude !== null && x.longitude !== null);
  return (
    <div className="grid gap-x-3 sm:grid-cols-2">
      {mayFindConsumers && (
        <Form.Item label="Consumer" extra="Leave empty when it is not at one consumer.">
          <ConsumerSelect className="w-full" value={value.consumerId} initialLabel={consumer ? `${consumer.accountNo} · ${consumer.name}` : consumerLabel} onChange={(consumerId) => set({ consumerId })} />
        </Form.Item>
      )}
      <Form.Item label="Asset" extra="A pump, valve or line from your asset list.">
        <WithAdd add={<AddAsset onCreated={(assetId) => set({ assetId })} />}><Select allowClear showSearch optionFilterProp="label" placeholder="None" value={value.assetId ?? undefined} onChange={(v) => set({ assetId: v ?? null })} options={assetChoices} /></WithAdd>
      </Form.Item>
      <Form.Item label="Address or landmark" className={zones.allowed ? undefined : "sm:col-span-2"}>
        <Input maxLength={300} placeholder={asset?.address ?? consumer?.address ?? "Corner Rizal St., beside the chapel"} value={value.address} onChange={(e) => set({ address: e.target.value })} />
      </Form.Item>
      {zones.allowed && (
        <Form.Item label="Zone">
          <WithAdd add={<AddZone onCreated={(zoneId) => set({ zoneId })} />}><Select allowClear showSearch optionFilterProp="label" placeholder={asset?.zoneName ?? consumer?.zoneName ?? "Choose the zone"} value={value.zoneId ?? undefined} onChange={(v) => set({ zoneId: v ?? null })} options={zones.options} /></WithAdd>
        </Form.Item>
      )}
      <LocationFields value={value.at} onChange={(at) => set({ at })} routeId={consumer?.routeId} around={known ? [known.latitude!, known.longitude!] : null} />
    </div>
  );
}
