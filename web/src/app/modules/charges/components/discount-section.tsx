import { useState } from "react";
import { Alert, Card, Form, Input, InputNumber, Radio, Select, Switch, Tag, Typography } from "antd";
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
import { useCloneDiscountType, useDiscountTypeList, usePresets, useSaveDiscountType, useSavePreset, useSurcharges, useTerminology } from "../hooks/use-charge-queries";
import { BLANK_DISCOUNT, normalizeDiscount, type DiscountType, type DiscountTypeRequest } from "../models/charge.model";
import { DISCOUNT_TOKENS, describeDiscount, fillTemplate, unknownToken, windowText } from "../utils/charge-summary";
import { suggestCode } from "@/shared/utils/suggest-code";
import { PresetFields, type PresetDraft } from "./preset-fields";
import { RowMore } from "./row-more";
import { PresetPicker } from "./preset-picker";
import { ScopeFields } from "./scope-fields";
import { StepModal, errorText } from "./step-modal";
import { TryBill } from "./try-bill";

const MANAGE = "waterworks:Discount:Manage";

const toRequest = (d: DiscountType): DiscountTypeRequest => {
  const { id: _id, ...rest } = d;
  return rest;
};

export function DiscountSection() {
  const words = useTerminology();
  const currency = useCurrency();
  const { data, isLoading } = useDiscountTypeList();
  const save = useSaveDiscountType();
  const clone = useCloneDiscountType();
  const [editing, setEditing] = useState<{ id?: string; body: DiscountTypeRequest } | null>(null);

  return (
    <Card>
      <div className="mb-3 flex items-start justify-between gap-4">
        <Typography.Paragraph type="secondary" className="!mb-0 max-w-2xl">
          {words.discount} types the location gives (senior citizen, lifeline, a negotiated rate). They are taken in the order below. Who is enrolled, and with which documents, is managed under Consumers → Discount enrollments.
        </Typography.Paragraph>
        <div className="flex shrink-0 gap-2">
          <ImportButton kinds={["discounts"]} />
          <PermissionGate permission={MANAGE}><Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing({ body: BLANK_DISCOUNT })}>New {words.discount.toLowerCase()}</Button></PermissionGate>
        </div>
      </div>
      <FitTable<DiscountType> rowKey="id" size="small" loading={isLoading} dataSource={data ?? []} pagination={false} scroll={{ x: "max-content" }}
        locale={{ emptyText: `No ${words.discount.toLowerCase()} types yet. Add the ones this location gives, for example Senior citizen: 20%, up to 30 m³.` }}
        columns={[
          { title: "Order", dataIndex: "sortOrder", width: 70 },
          { title: "Code", dataIndex: "code" },
          { title: "Name", dataIndex: "name" },
          { title: "Takes off", key: "v", render: (_, d) => `${d.method === "Percent" ? `${d.value}%` : formatMoney(d.value, currency)} of ${d.appliesTo === "WaterCharge" ? "water" : "water + surcharges"}` },
          { title: "Up to", dataIndex: "maxConsumption", render: (v: number | null) => (v === null ? "Any use" : `${v} m³`) },
          { title: "Legal basis", dataIndex: "legalBasis", render: (v: string | null) => v ?? "—" },
          { title: "Combines", dataIndex: "canStack", render: (v: boolean) => (v ? <Tag>With others</Tag> : <Tag color="gold">Alone</Tag>) },
          { title: "In force", key: "w", render: (_, d) => windowText(d.effectiveFrom, d.effectiveTo) },
          { title: "Status", dataIndex: "isActive", render: (v: boolean) => <ActiveTag active={v} /> },
          {
            title: "", key: "a", render: (_, d) => (
              <RowActions>
                <PermissionGate permission={MANAGE}>
                  <IconAction title="Edit" icon={<EditOutlined />} write onClick={() => setEditing({ id: d.id, body: toRequest(d) })} />
                  <RowMore clonePermission={MANAGE} cloning={clone.isPending && clone.variables === d.id} onClone={() => clone.mutate(d.id)} preset={{ kind: "Discount", title: d.name, description: describeDiscount(toRequest(d), currency), values: toRequest(d) }} />
                  <IconAction title={d.isActive ? "Turn off" : "Turn on"} icon={<PoweroffOutlined />} write onClick={() => save.mutate({ id: d.id, body: { ...toRequest(d), isActive: !d.isActive } })} />
                </PermissionGate>
              </RowActions>
            ),
          },
        ]} />
      {editing && <DiscountModal key={editing.id ?? "new"} editing={editing} onClose={() => setEditing(null)} />}
    </Card>
  );
}

export function DiscountModal({ editing, onClose, preset }: { editing: { id?: string; body: DiscountTypeRequest }; onClose: () => void; preset?: PresetDraft }) {
  const words = useTerminology();
  const currency = useCurrency();
  const { data: presets } = usePresets();
  const { data: allSurcharges } = useSurcharges();
  // E-VAT has its own switch, No E-VAT.
  const surcharges = allSurcharges?.filter((s) => !s.isVat);
  const save = useSaveDiscountType();
  const savePreset = useSavePreset();
  const [meta, setMeta] = useState<PresetDraft | null>(preset ?? null);
  const [newPreset, setNewPreset] = useState(false);
  const [d, setD] = useState<DiscountTypeRequest>(normalizeDiscount(editing.body));
  // The code follows the name until someone types their own; an existing discount or a preset keeps its code.
  const [codeEdited, setCodeEdited] = useState(!!editing.id || editing.body.code.length > 0);
  const set = (patch: Partial<DiscountTypeRequest>) => setD((x) => ({ ...x, ...patch }));
  const bad = unknownToken(d.labelTemplate, DISCOUNT_TOKENS);
  const shown = d.method === "Percent" ? `${d.value}%` : d.value.toFixed(2);
  const example = d.labelTemplate ? fillTemplate(d.labelTemplate, { name: d.name || "Senior citizen", code: d.code || "SENIOR", value: shown }) : d.method === "Percent" ? `${d.name || "Senior citizen"} (${shown})` : d.name || "Senior citizen";
  const valueOk = d.value > 0 && (d.method === "Fixed" || d.value <= 100);

  return (
    <>
    <StepModal open title={meta ? `Preset: ${meta.title || "new"}` : editing.id ? `Change ${editing.body.name}` : `New ${words.discount.toLowerCase()}`} saving={save.isPending || savePreset.isPending} error={errorText(save.error ?? savePreset.error)} onClose={onClose}
      onSave={async () => {
        if (meta) await savePreset.mutateAsync({ id: meta.id, body: { kind: "Discount", title: meta.title, description: meta.description, values: d, sortOrder: meta.sortOrder } });
        else await save.mutateAsync({ id: editing.id, body: d });
        onClose();
      }}
      steps={[
        {
          title: "Name", valid: d.code.trim().length > 0 && d.name.trim().length > 0 && !bad && (!meta || meta.title.trim().length > 0), content: (
            <Form layout="vertical">
              {meta ? <PresetFields draft={meta} onChange={setMeta} /> : !editing.id && <PresetPicker presets={presets?.discounts} onPick={(v) => { setD(normalizeDiscount(v)); setCodeEdited(true); }} onAdd={() => setNewPreset(true)} addLabel={`Add a ${words.discount.toLowerCase()} preset`} />}
              <div className="grid grid-cols-3 gap-3">
                <Form.Item label="Code" extra="Short and unique. Filled in from the name."><Input value={d.code} onChange={(e) => { set({ code: e.target.value }); setCodeEdited(true); }} maxLength={16} placeholder="SENIOR" /></Form.Item>
                <Form.Item label="Name" className="col-span-2" extra="What the consumer reads on the bill."><Input value={d.name} onChange={(e) => set({ name: e.target.value, ...(codeEdited ? {} : { code: suggestCode(e.target.value) }) })} maxLength={100} placeholder="Senior citizen" /></Form.Item>
              </div>
              <Form.Item label="Legal basis" extra="Optional. The law or ordinance it comes from, kept for the record."><Input maxLength={200} placeholder="RA 9994 (Expanded Senior Citizens Act)" value={d.legalBasis ?? ""} onChange={(e) => set({ legalBasis: e.target.value || null })} /></Form.Item>
              <Form.Item label="Bill text" extra="Optional. Use {name}, {code} and {value} (5% or the amount)." validateStatus={bad ? "error" : undefined} help={bad ? `{${bad}} can't be used here.` : undefined}>
                <Input maxLength={200} placeholder="{name} ({value})" value={d.labelTemplate ?? ""} onChange={(e) => set({ labelTemplate: e.target.value || null })} />
              </Form.Item>
              <Alert type="info" message={<>On the bill: <strong>{example}</strong></>} />
            </Form>
          ),
        },
        {
          title: "Amount", valid: valueOk, content: (
            <Form layout="vertical">
              <Form.Item label="It takes off">
                <Radio.Group optionType="button" value={d.method} onChange={(e) => set({ method: e.target.value })} options={[{ value: "Percent", label: "A percentage" }, { value: "Fixed", label: "A fixed amount" }]} />
              </Form.Item>
              <div className="grid gap-3 sm:grid-cols-3">
                <Form.Item label={d.method === "Percent" ? "Percent" : "Amount"}><InputNumber className="w-full" min={0} max={d.method === "Percent" ? 100 : undefined} precision={2} value={d.value} onChange={(v) => set({ value: v ?? 0 })} /></Form.Item>
                <Form.Item label={d.consumptionRule === "FirstCubicMetersOnly" ? "First (m³)" : "Only up to (m³)"} extra="Empty: any use."><InputNumber className="w-full" min={0} precision={3} value={d.maxConsumption} onChange={(v) => set({ maxConsumption: v })} /></Form.Item>
                <Form.Item label="Most per bill" extra="Empty: no ceiling."><InputNumber className="w-full" min={0} precision={2} value={d.maxAmountPerBill} onChange={(v) => set({ maxAmountPerBill: v })} /></Form.Item>
              </div>
              {d.maxConsumption !== null && (
                <Form.Item label="The limit means">
                  <Radio.Group optionType="button" value={d.consumptionRule} onChange={(e) => set({ consumptionRule: e.target.value })}
                    options={[{ value: "OnlyIfBillAtMost", label: "No discount on a bigger bill" }, { value: "FirstCubicMetersOnly", label: "Discount only the first m³" }]} />
                </Form.Item>
              )}
              <Form.Item label="Taken from">
                <Select value={d.appliesTo} onChange={(v) => set({ appliesTo: v })} options={[{ value: "WaterCharge", label: "The water charge only" }, { value: "WaterAndSurcharges", label: "The water charge and the surcharges" }]} />
              </Form.Item>
            </Form>
          ),
        },
        {
          title: "Rules", content: (
            <Form layout="vertical">
              <Form.Item label="Documents to show" extra="Type a document and press Enter. All must be on file before approval.">
                <Select mode="tags" open={false} value={d.requiredDocuments} onChange={(v) => set({ requiredDocuments: v })} tokenSeparators={[","]} />
              </Form.Item>
              <div className="grid gap-3 sm:grid-cols-2">
                <Form.Item label="An approval lasts (months)"><InputNumber className="w-full" min={1} max={120} precision={0} value={d.validityMonths} onChange={(v) => set({ validityMonths: v ?? 12 })} /></Form.Item>
                <Form.Item label="Needs an ID number" extra="The Senior citizen or PWD ID number must be recorded before approval.">
                  <Switch checked={d.requiresIdNumber} onChange={(v) => set({ requiresIdNumber: v })} />
                </Form.Item>
                <Form.Item label="Combined with other discounts" extra="Off: never added to another discount. The consumer gets whichever makes the lower bill. Use this for senior and PWD.">
                  <Switch checked={d.canStack} onChange={(v) => set({ canStack: v })} />
                </Form.Item>
                <Form.Item label="No E-VAT" extra="On: a bill given this discount is not charged E-VAT. It is charged again when the discount ends or the bill is over its limit. Can be changed for one consumer in their application.">
                  <Switch checked={d.exemptsVat} onChange={(v) => set({ exemptsVat: v })} />
                </Form.Item>
              </div>
              <Form.Item label="Also waives these charges" extra="A consumer given this discount is not charged them, for example a garbage fee.">
                <Select mode="multiple" allowClear placeholder="None" value={(d.waivedSurchargeIds ?? []).filter((id) => (surcharges ?? []).some((s) => s.id === id))}
                  onChange={(v) => set({ waivedSurchargeIds: v })} options={(surcharges ?? []).map((s) => ({ value: s.id, label: s.name }))} />
              </Form.Item>
              <ScopeFields value={d} onChange={set} withClassification={false} orderHint="Priority: lower numbers are taken first." />
              <Form.Item label="Given to new applicants"><Switch checked={d.isActive} onChange={(v) => set({ isActive: v })} /></Form.Item>
            </Form>
          ),
        },
        {
          title: "Check", content: (
            <>
              <Alert className="mb-4" type="info" showIcon message={describeDiscount(d, currency, (surcharges ?? []).filter((s) => (d.waivedSurchargeIds ?? []).includes(s.id)).map((s) => s.name))} />
              <TryBill editingId={editing.id ?? null} draftDiscount={d} />
            </>
          ),
        },
      ]} />
    {newPreset && <DiscountModal key="new-preset" editing={{ body: BLANK_DISCOUNT }} preset={{ title: "", description: "", sortOrder: 0 }} onClose={() => setNewPreset(false)} />}
    </>
  );
}
