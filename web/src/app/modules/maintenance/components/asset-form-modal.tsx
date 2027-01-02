import { useEffect, useState } from "react";
import { DatePicker, Form, Input, InputNumber, Modal, Select, Switch } from "antd";
import dayjs from "dayjs";
import { isHalf, LocationFields, NO_COORDINATES } from "@/app/modules/map/components/location-fields";
import { AddZone } from "@/app/modules/structure/components/add-config";
import { WithAdd } from "@/shared/components/with-add";
import { useCurrency } from "@/shared/hooks/use-currency";
import { ASSET_KIND_LABEL, choices, CONDITION_LABEL } from "../constants/label.const";
import { useZoneChoices } from "../hooks/use-choices";
import { useSaveAsset } from "../hooks/use-maintenance-queries";
import type { Asset, AssetRequest } from "../models/maintenance.model";

const BLANK: AssetRequest = {
  code: "", name: "", kind: "Pump", condition: "Good", zoneId: null, address: null, latitude: null, longitude: null, specification: null, manufacturer: null, serialNo: null, installedOn: null, lifeYears: null, cost: null, notes: null, isActive: true,
};
const text = (v: string | null) => v?.trim() || null;

export function AssetFormModal({ open, editing, onClose, onSaved }: { open: boolean; editing: Asset | null; onClose: () => void; onSaved?: (asset: Asset) => void }) {
  const save = useSaveAsset();
  const currency = useCurrency();
  const zones = useZoneChoices();
  const [draft, setDraft] = useState<AssetRequest>(BLANK);
  const set = (part: Partial<AssetRequest>) => setDraft((d) => ({ ...d, ...part }));
  useEffect(() => {
    if (open) setDraft(editing ? (Object.fromEntries(Object.keys(BLANK).map((k) => [k, editing[k as keyof AssetRequest]])) as unknown as AssetRequest) : BLANK);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open]);
  const at = open ? { lat: draft.latitude, lng: draft.longitude } : NO_COORDINATES;
  return (
    <Modal open={open} title={editing ? `Edit ${editing.name}` : "Add an asset"} okText="Save" width={680} maskClosable={false} onCancel={onClose} okButtonProps={{ disabled: !draft.code.trim() || !draft.name.trim() || isHalf(at), loading: save.isPending }}
      onOk={async () => {
        const saved = await save.mutateAsync({ id: editing?.id ?? null, body: { ...draft, code: draft.code.trim(), name: draft.name.trim(), address: text(draft.address), specification: text(draft.specification), manufacturer: text(draft.manufacturer), serialNo: text(draft.serialNo), notes: text(draft.notes) } });
        onSaved?.(saved);
        onClose();
      }}>
      <Form layout="vertical">
        <div className="grid gap-x-3 sm:grid-cols-2">
          <Form.Item label="Code" required><Input maxLength={30} placeholder="PMP-01" value={draft.code} onChange={(e) => set({ code: e.target.value })} /></Form.Item>
          <Form.Item label="Name" required><Input maxLength={200} placeholder="Booster pump, Zone 3" value={draft.name} onChange={(e) => set({ name: e.target.value })} /></Form.Item>
          <Form.Item label="Kind"><Select value={draft.kind} onChange={(kind) => set({ kind })} options={choices(ASSET_KIND_LABEL)} /></Form.Item>
          <Form.Item label="Condition"><Select value={draft.condition} onChange={(condition) => set({ condition })} options={choices(CONDITION_LABEL)} /></Form.Item>
          <Form.Item label="Zone"><WithAdd add={<AddZone onCreated={(zoneId) => set({ zoneId })} />}><Select allowClear showSearch optionFilterProp="label" value={draft.zoneId ?? undefined} onChange={(v) => set({ zoneId: v ?? null })} options={zones.options} /></WithAdd></Form.Item>
          <Form.Item label="Address or landmark"><Input maxLength={300} value={draft.address ?? ""} onChange={(e) => set({ address: e.target.value })} /></Form.Item>
          <LocationFields value={at} onChange={({ lat, lng }) => set({ latitude: lat, longitude: lng })} />
          <Form.Item label="Specification"><Input maxLength={200} placeholder="7.5 HP, 3-phase" value={draft.specification ?? ""} onChange={(e) => set({ specification: e.target.value })} /></Form.Item>
          <Form.Item label="Manufacturer"><Input maxLength={100} value={draft.manufacturer ?? ""} onChange={(e) => set({ manufacturer: e.target.value })} /></Form.Item>
          <Form.Item label="Serial number"><Input maxLength={100} value={draft.serialNo ?? ""} onChange={(e) => set({ serialNo: e.target.value })} /></Form.Item>
          <Form.Item label="Installed on"><DatePicker className="w-full" format="MMM D, YYYY" value={draft.installedOn ? dayjs(draft.installedOn) : null} onChange={(d) => set({ installedOn: d?.format("YYYY-MM-DD") ?? null })} /></Form.Item>
          <Form.Item label="Expected life"><InputNumber className="w-full!" min={1} max={200} precision={0} suffix="years" value={draft.lifeYears} onChange={(lifeYears) => set({ lifeYears })} /></Form.Item>
          <Form.Item label={`Price when bought (${currency})`}><InputNumber className="w-full!" min={0} precision={2} value={draft.cost} onChange={(cost) => set({ cost })} /></Form.Item>
        </div>
        <Form.Item label="Notes"><Input.TextArea rows={2} maxLength={1000} value={draft.notes ?? ""} onChange={(e) => set({ notes: e.target.value })} /></Form.Item>
        {editing && <Form.Item label="In use" extra="Turn it off when the asset is retired. Its history stays."><Switch checked={draft.isActive} onChange={(isActive) => set({ isActive })} /></Form.Item>}
      </Form>
    </Modal>
  );
}
