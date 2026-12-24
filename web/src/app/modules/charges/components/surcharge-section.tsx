import { useState } from "react";
import { Alert, Card, Form, Input, InputNumber, Radio, Select, Switch, Typography } from "antd";
import { EditOutlined, PlusOutlined, PoweroffOutlined } from "@ant-design/icons";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { ImportButton } from "@/app/modules/import/components/import-button";
import { RowActions } from "@/shared/components/row-actions";
import { ActiveTag } from "@/shared/components/active-tag";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { useCloneSurcharge, usePresets, useSavePreset, useSaveSurcharge, useSurcharges, useTerminology } from "../hooks/use-charge-queries";
import { BLANK_SURCHARGE, normalizeSurcharge, type Surcharge, type SurchargeRequest } from "../models/charge.model";
import { describeSurcharge, windowText } from "../utils/charge-summary";
import { PresetFields, type PresetDraft } from "./preset-fields";
import { RowMore } from "./row-more";
import { PresetPicker } from "./preset-picker";
import { ScopeFields } from "./scope-fields";
import { StepModal, errorText } from "./step-modal";
import { TryBill } from "./try-bill";

const EDIT = "waterworks:Rates:Edit";
const CREATE = "waterworks:Rates:Create";

export const toRequest = (s: Surcharge): SurchargeRequest => ({
  name: s.name, method: s.method, amount: s.amount, minAmount: s.minAmount, maxAmount: s.maxAmount, classificationId: s.classificationId,
  effectiveFrom: s.effectiveFrom, effectiveTo: s.effectiveTo, sortOrder: s.sortOrder, isActive: s.isActive, base: s.base,
});

export function SurchargeSection() {
  const words = useTerminology();
  const currency = useCurrency();
  const { data, isLoading } = useSurcharges();
  const save = useSaveSurcharge();
  const clone = useCloneSurcharge();
  const [editing, setEditing] = useState<{ id?: string; body: SurchargeRequest } | null>(null);

  return (
    <Card>
      <div className="mb-3 flex items-start justify-between gap-4">
        <Typography.Paragraph type="secondary" className="!mb-0 max-w-2xl">
          {words.surcharge}s added to bills, such as garbage, sewer or maintenance: a fixed amount or a percentage of the water charge. E-VAT has its own tab.
        </Typography.Paragraph>
        <div className="flex shrink-0 gap-2">
          <ImportButton kinds={["surcharges"]} />
          <PermissionGate permission={CREATE}><Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing({ body: BLANK_SURCHARGE })}>New {words.surcharge.toLowerCase()}</Button></PermissionGate>
        </div>
      </div>
      <FitTable<Surcharge> rowKey="id" size="small" loading={isLoading} dataSource={(data ?? []).filter((s) => !s.isVat)} pagination={false}
        locale={{ emptyText: `No ${words.surcharge.toLowerCase()}s. Bills carry the water charge and E-VAT alone.` }}
        columns={[
          { title: "Name", dataIndex: "name" },
          { title: "Amount", key: "v", align: "right", render: (_, s) => (s.method === "Percent" ? `${s.amount}% of water` : formatMoney(s.amount, currency)) },
          { title: "For", dataIndex: "classificationName", render: (v: string | null) => v ?? "Every consumer" },
          { title: "In force", key: "w", render: (_, s) => windowText(s.effectiveFrom, s.effectiveTo) },
          { title: "Status", dataIndex: "isActive", render: (v: boolean) => <ActiveTag active={v} /> },
          {
            title: "", key: "a", render: (_, s) => (
              <RowActions>
                <PermissionGate permission={EDIT}>
                  <IconAction title="Edit" icon={<EditOutlined />} write onClick={() => setEditing({ id: s.id, body: toRequest(s) })} />
                  <IconAction title={s.isActive ? "Turn off" : "Turn on"} icon={<PoweroffOutlined />} write onClick={() => save.mutate({ id: s.id, body: { ...toRequest(s), isActive: !s.isActive } })} />
                </PermissionGate>
                <RowMore clonePermission={CREATE} cloning={clone.isPending && clone.variables === s.id} onClone={() => clone.mutate(s.id)} preset={{ kind: "Surcharge", title: s.name, description: describeSurcharge(toRequest(s), currency), values: toRequest(s) }} />
              </RowActions>
            ),
          },
        ]} />
      <Typography.Paragraph type="secondary" className="mb-0 mt-3">A change applies to the bills made after it. Make the month's bills again to include it in drafts.</Typography.Paragraph>
      {editing && <SurchargeModal key={editing.id ?? "new"} editing={editing} onClose={() => setEditing(null)} />}
    </Card>
  );
}

export function SurchargeModal({ editing, onClose, preset }: { editing: { id?: string; body: SurchargeRequest }; onClose: () => void; preset?: PresetDraft }) {
  const words = useTerminology();
  const currency = useCurrency();
  const { data: presets } = usePresets();
  const save = useSaveSurcharge();
  const savePreset = useSavePreset();
  const [meta, setMeta] = useState<PresetDraft | null>(preset ?? null);
  const [newPreset, setNewPreset] = useState(false);
  const [s, setS] = useState<SurchargeRequest>(normalizeSurcharge(editing.body));
  const set = (patch: Partial<SurchargeRequest>) => setS((x) => ({ ...x, ...patch }));
  const amountOk = s.amount > 0 && (s.method !== "Percent" || s.amount <= 100);

  return (
    <>
    <StepModal open title={meta ? `Preset: ${meta.title || "new"}` : editing.id ? `Change ${editing.body.name}` : `New ${words.surcharge.toLowerCase()}`} saving={save.isPending || savePreset.isPending} error={errorText(save.error ?? savePreset.error)} onClose={onClose}
      onSave={async () => {
        if (meta) await savePreset.mutateAsync({ id: meta.id, body: { kind: "Surcharge", title: meta.title, description: meta.description, values: s, sortOrder: meta.sortOrder } });
        else await save.mutateAsync({ id: editing.id, body: s });
        onClose();
      }}
      steps={[
        {
          title: "Name and amount", valid: s.name.trim().length > 0 && amountOk && (!meta || meta.title.trim().length > 0), content: (
            <Form layout="vertical">
              {meta ? <PresetFields draft={meta} onChange={setMeta} /> : !editing.id && <PresetPicker presets={presets?.surcharges} onPick={(v) => setS(normalizeSurcharge(v))} onAdd={() => setNewPreset(true)} addLabel={`Add a ${words.surcharge.toLowerCase()} preset`} />}
              <Form.Item label="Name" extra="What the consumer reads on the bill."><Input maxLength={100} placeholder="Garbage fee" value={s.name} onChange={(e) => set({ name: e.target.value })} /></Form.Item>
              <Form.Item label="It is">
                <Radio.Group optionType="button" value={s.method} onChange={(e) => set({ method: e.target.value })} options={[{ value: "Fixed", label: "A fixed amount" }, { value: "Percent", label: "A percentage of the water charge" }, { value: "PerCubicMeter", label: "An amount for each m³" }]} />
              </Form.Item>
              <div className="grid gap-3 sm:grid-cols-3">
                <Form.Item label={s.method === "Percent" ? "Percent" : s.method === "PerCubicMeter" ? "Per m³" : "Amount"}><InputNumber className="w-full" min={0} max={s.method === "Percent" ? 100 : undefined} precision={s.method === "PerCubicMeter" ? 4 : 2} value={s.amount} onChange={(v) => set({ amount: v ?? 0 })} /></Form.Item>
                {s.method === "Percent" && <Form.Item label="At least" extra="Empty: none."><InputNumber className="w-full" min={0} precision={2} value={s.minAmount} onChange={(v) => set({ minAmount: v })} /></Form.Item>}
                {s.method === "Percent" && <Form.Item label="At most" extra="Empty: none."><InputNumber className="w-full" min={0} precision={2} value={s.maxAmount} onChange={(v) => set({ maxAmount: v })} /></Form.Item>}
              </div>
              {s.method === "Percent" && (
                <Form.Item label="Taken from" extra="Before discounts, or after the ones that come off the water charge.">
                  <Select value={s.base} onChange={(v) => set({ base: v })} options={[{ value: "Water", label: "The water charge" }, { value: "NetWater", label: "The water charge after discounts" }]} />
                </Form.Item>
              )}
            </Form>
          ),
        },
        {
          title: "When and who", content: (
            <Form layout="vertical">
              <ScopeFields value={s} onChange={set} orderHint="Lower numbers come first on the bill." />
              <Form.Item label={`Add this ${words.surcharge.toLowerCase()} to bills`}><Switch checked={s.isActive} onChange={(v) => set({ isActive: v })} /></Form.Item>
            </Form>
          ),
        },
        {
          title: "Check", content: (
            <>
              <Alert className="mb-4" type="info" showIcon message={describeSurcharge(s, currency)} />
              <TryBill editingId={editing.id ?? null} draftSurcharge={s} />
            </>
          ),
        },
      ]} />
    {newPreset && <SurchargeModal key="new-preset" editing={{ body: BLANK_SURCHARGE }} preset={{ title: "", description: "", sortOrder: 0 }} onClose={() => setNewPreset(false)} />}
    </>
  );
}
