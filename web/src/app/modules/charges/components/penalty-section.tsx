import { useState } from "react";
import { Alert, Card, Form, Input, InputNumber, Radio, Switch, Typography } from "antd";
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
import { useClonePenalty, usePenalties, usePresets, useSavePenalty, useSavePreset, useTerminology } from "../hooks/use-charge-queries";
import { BLANK_PENALTY, type Penalty, type PenaltyRequest } from "../models/charge.model";
import { PENALTY_TOKENS, describePenalty, fillTemplate, unknownToken, windowText } from "../utils/charge-summary";
import { PresetFields, type PresetDraft } from "./preset-fields";
import { RowMore } from "./row-more";
import { PresetPicker } from "./preset-picker";
import { ScopeFields } from "./scope-fields";
import { StepModal, errorText } from "./step-modal";
import { TryBill } from "./try-bill";

const EDIT = "waterworks:Location Settings:Edit";

const toRequest = (p: Penalty): PenaltyRequest => ({
  name: p.name, isEnabled: p.isEnabled, method: p.method, value: p.value, graceDays: p.graceDays, recurrence: p.recurrence, capPercent: p.capPercent, minAmount: p.minAmount,
  maxAmount: p.maxAmount, classificationId: p.classificationId, effectiveFrom: p.effectiveFrom, effectiveTo: p.effectiveTo, labelTemplate: p.labelTemplate, sortOrder: p.sortOrder,
});

export function PenaltySection() {
  const words = useTerminology();
  const currency = useCurrency();
  const { data, isLoading } = usePenalties();
  const save = useSavePenalty();
  const clone = useClonePenalty();
  const [editing, setEditing] = useState<{ id?: string; body: PenaltyRequest } | null>(null);

  return (
    <Card>
      <div className="mb-3 flex items-start justify-between gap-4">
        <Typography.Paragraph type="secondary" className="!mb-0 max-w-2xl">
          {words.penalty} types the location charges when a bill is paid late. Each has its own name, amount, grace days and dates, and each is a line on the consumer's next bill. A consumer can be exempted on their own page.
        </Typography.Paragraph>
        <div className="flex shrink-0 gap-2">
          <ImportButton kinds={["penalties"]} />
          <PermissionGate permission={EDIT}><Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing({ body: BLANK_PENALTY })}>New {words.penalty.toLowerCase()}</Button></PermissionGate>
        </div>
      </div>
      <FitTable<Penalty> rowKey="id" size="small" loading={isLoading} dataSource={data ?? []} pagination={false}
        locale={{ emptyText: `No ${words.penalty.toLowerCase()} types. Late payments are not charged.` }}
        columns={[
          { title: "Name", dataIndex: "name" },
          { title: "Charges", key: "v", render: (_, p) => (p.method === "Percent" ? `${p.value}% of unpaid` : formatMoney(p.value, currency)) },
          { title: "Grace", dataIndex: "graceDays", render: (v: number) => `${v} day${v === 1 ? "" : "s"}` },
          { title: "Repeats", dataIndex: "recurrence", render: (v: string) => (v === "Once" ? "Once per bill" : "Every bill run") },
          { title: "For", dataIndex: "classificationName", render: (v: string | null) => v ?? "Every consumer" },
          { title: "In force", key: "w", render: (_, p) => windowText(p.effectiveFrom, p.effectiveTo) },
          { title: "Status", dataIndex: "isEnabled", render: (v: boolean) => <ActiveTag active={v} /> },
          {
            title: "", key: "a", render: (_, p) => (
              <RowActions>
                <PermissionGate permission={EDIT}>
                  <IconAction title="Edit" icon={<EditOutlined />} write onClick={() => setEditing({ id: p.id, body: toRequest(p) })} />
                  <RowMore clonePermission={EDIT} cloning={clone.isPending && clone.variables === p.id} onClone={() => clone.mutate(p.id)} preset={{ kind: "Penalty", title: p.name, description: describePenalty(toRequest(p), currency), values: toRequest(p) }} />
                  <IconAction title={p.isEnabled ? "Turn off" : "Turn on"} icon={<PoweroffOutlined />} write onClick={() => save.mutate({ id: p.id, body: { ...toRequest(p), isEnabled: !p.isEnabled } })} />
                </PermissionGate>
              </RowActions>
            ),
          },
        ]} />
      <Typography.Paragraph type="secondary" className="mb-0 mt-3">
        Penalties are worked out when the bills are made, from what the ledger shows unpaid then, and become final when the bills are posted. A change applies to the bills made after it.
      </Typography.Paragraph>
      {editing && <PenaltyModal key={editing.id ?? "new"} editing={editing} onClose={() => setEditing(null)} />}
    </Card>
  );
}

export function PenaltyModal({ editing, onClose, preset }: { editing: { id?: string; body: PenaltyRequest }; onClose: () => void; preset?: PresetDraft }) {
  const words = useTerminology();
  const currency = useCurrency();
  const { data: presets } = usePresets();
  const save = useSavePenalty();
  const savePreset = useSavePreset();
  const [meta, setMeta] = useState<PresetDraft | null>(preset ?? null);
  const [newPreset, setNewPreset] = useState(false);
  const [p, setP] = useState<PenaltyRequest>(editing.body);
  const set = (patch: Partial<PenaltyRequest>) => setP((x) => ({ ...x, ...patch }));
  const bad = unknownToken(p.labelTemplate, PENALTY_TOKENS);
  const example = fillTemplate(p.labelTemplate || "{name} on bill {bill} ({basis})", { name: p.name || "Late fee", bill: "B-00000001", basis: p.method === "Percent" ? `${p.value}% of 378.00 unpaid` : "late payment" });
  const valueOk = p.value > 0 && (p.method === "Flat" || p.value <= 100);

  return (
    <>
    <StepModal open title={meta ? `Preset: ${meta.title || "new"}` : editing.id ? `Change ${editing.body.name}` : `New ${words.penalty.toLowerCase()}`} saving={save.isPending || savePreset.isPending} error={errorText(save.error ?? savePreset.error)} onClose={onClose}
      onSave={async () => {
        if (meta) await savePreset.mutateAsync({ id: meta.id, body: { kind: "Penalty", title: meta.title, description: meta.description, values: p, sortOrder: meta.sortOrder } });
        else await save.mutateAsync({ id: editing.id, body: p });
        onClose();
      }}
      steps={[
        {
          title: "Name", valid: p.name.trim().length > 0 && !bad && (!meta || meta.title.trim().length > 0), content: (
            <Form layout="vertical">
              {meta ? <PresetFields draft={meta} onChange={setMeta} /> : !editing.id && <PresetPicker presets={presets?.penalties} onPick={(v) => setP({ ...v })} onAdd={() => setNewPreset(true)} addLabel={`Add a ${words.penalty.toLowerCase()} preset`} />}
              <Form.Item label="Name" extra="What the consumer reads on the bill."><Input maxLength={100} placeholder="Late payment fee" value={p.name} onChange={(e) => set({ name: e.target.value })} /></Form.Item>
              <Form.Item label="Bill text" extra="Optional. Use {name}, {bill} (the overdue bill) and {basis} (how it was worked out)." validateStatus={bad ? "error" : undefined} help={bad ? `{${bad}} can't be used here.` : undefined}>
                <Input maxLength={200} placeholder="{name} on bill {bill} ({basis})" value={p.labelTemplate ?? ""} onChange={(e) => set({ labelTemplate: e.target.value || null })} />
              </Form.Item>
              <Alert type="info" message={<>On the bill: <strong>{example}</strong></>} />
            </Form>
          ),
        },
        {
          title: "Amount", valid: valueOk, content: (
            <Form layout="vertical">
              <Form.Item label="The penalty is">
                <Radio.Group optionType="button" value={p.method} onChange={(e) => set({ method: e.target.value })} options={[{ value: "Percent", label: "A percentage of what is unpaid" }, { value: "Flat", label: "A fixed amount" }]} />
              </Form.Item>
              <div className="grid gap-3 sm:grid-cols-3">
                <Form.Item label={p.method === "Percent" ? "Percent" : "Amount"}><InputNumber className="w-full" min={0} max={p.method === "Percent" ? 100 : undefined} precision={2} value={p.value} onChange={(v) => set({ value: v ?? 0 })} /></Form.Item>
                <Form.Item label="Grace days" extra="After the penalty date."><InputNumber className="w-full" min={0} max={365} precision={0} value={p.graceDays} onChange={(v) => set({ graceDays: v ?? 0 })} /></Form.Item>
                <Form.Item label="Cap (% of the bill)" extra="Empty: no cap."><InputNumber className="w-full" min={0} max={1000} precision={2} value={p.capPercent} onChange={(v) => set({ capPercent: v })} /></Form.Item>
                <Form.Item label="At least" extra="Per line. Empty: none."><InputNumber className="w-full" min={0} precision={2} value={p.minAmount} onChange={(v) => set({ minAmount: v })} /></Form.Item>
                <Form.Item label="At most" extra="Per line. Empty: none."><InputNumber className="w-full" min={0} precision={2} value={p.maxAmount} onChange={(v) => set({ maxAmount: v })} /></Form.Item>
              </div>
              <Form.Item label="How often">
                <Radio.Group optionType="button" value={p.recurrence} onChange={(e) => set({ recurrence: e.target.value })} options={[{ value: "Once", label: "Once for each overdue bill" }, { value: "EveryBill", label: "Again with every bill run" }]} />
              </Form.Item>
            </Form>
          ),
        },
        {
          title: "When and who", content: (
            <Form layout="vertical">
              <ScopeFields value={p} onChange={set} orderHint="Lower numbers come first on the bill." />
              <Form.Item label={`Charge this ${words.penalty.toLowerCase()}`}><Switch checked={p.isEnabled} onChange={(v) => set({ isEnabled: v })} /></Form.Item>
            </Form>
          ),
        },
        {
          title: "Check", content: (
            <>
              <Alert className="mb-4" type="info" showIcon message={describePenalty(p, currency)} />
              <TryBill editingId={editing.id ?? null} draftPenalty={p} withOverdue />
            </>
          ),
        },
      ]} />
    {newPreset && <PenaltyModal key="new-preset" editing={{ body: BLANK_PENALTY }} preset={{ title: "", description: "", sortOrder: 0 }} onClose={() => setNewPreset(false)} />}
    </>
  );
}
